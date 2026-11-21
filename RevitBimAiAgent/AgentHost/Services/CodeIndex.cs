using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Data.Sqlite;
using RevitBimAiAgent.AgentHost.Models;

namespace RevitBimAiAgent.AgentHost.Services;

/// <summary>What <see cref="CodeIndex.BuildAsync"/> did.</summary>
public sealed record IndexBuild(string Path, int Chunks, IReadOnlyList<string> Models, IReadOnlyDictionary<string, double> EmbedSeconds, double Seconds, long Bytes);

/// <summary>Hits of a search, and why it was weaker than asked (no embeddings: keyword only).</summary>
public sealed record CodeSearch(IReadOnlyList<CodeChunk> Hits, string? Warning = null);

/// <summary>
/// The local building-code index (Step 5): one SQLite file with the chunks, an FTS5 table (BM25 keyword search) and
/// each chunk's embedding per model. Built once by <c>--build-index</c>; searched in memory for the vectors and in
/// SQLite for the keywords, fused by <see cref="RankFusion"/>. The code text stays on this machine.
/// </summary>
public sealed class CodeIndex : IDisposable
{
    /// <summary>Chunks each search returns (the agent's 8K context holds six with the prompt and tools).</summary>
    public const int Top = 6;

    /// <summary>Candidates from each ranking before fusion.</summary>
    public const int Candidates = 50;

    private const int Batch = 32;

    private readonly SqliteConnection _db;
    private readonly IReadOnlyList<CodeChunk> _chunks;
    private readonly Func<string, IEmbedder> _embedderFor;
    private readonly Dictionary<string, float[][]> _vectors = new(StringComparer.Ordinal);
    private readonly Dictionary<string, IEmbedder> _embedders = new(StringComparer.Ordinal);
    private readonly object _gate = new();

    private CodeIndex(SqliteConnection db, IReadOnlyList<CodeChunk> chunks, IReadOnlyList<string> models, Func<string, IEmbedder> embedderFor)
    {
        _db = db;
        _chunks = chunks;
        Models = models;
        _embedderFor = embedderFor;
    }

    /// <summary>%LOCALAPPDATA%\TroyBimTools\RevitBimAiAgent\codeindex.db.</summary>
    public static string DefaultPath { get; } = System.IO.Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TroyBimTools", "RevitBimAiAgent", "codeindex.db");

    /// <summary>The embedding models in the index; the first is the one searches use unless told otherwise.</summary>
    public IReadOnlyList<string> Models { get; }

    public string? DefaultModel => Models.Count > 0 ? Models[0] : null;

    public int Count => _chunks.Count;

    public IReadOnlyList<CodeChunk> Chunks => _chunks;

    /// <summary>
    /// Builds the index from <paramref name="chunksPath"/> into <paramref name="dbPath"/>, with an embedding per chunk for
    /// each model (the first becomes the default). Written beside it first, so a failed build leaves the old index.
    /// </summary>
    public static async Task<IndexBuild> BuildAsync(string chunksPath, string dbPath, IReadOnlyList<IEmbedder> embedders, Action<string>? progress, CancellationToken cancellationToken)
    {
        var clock = Stopwatch.StartNew();
        List<CodeChunk> chunks = ChunkFile.Read(chunksPath).ToList();
        if (chunks.Count == 0)
        {
            throw new InvalidDataException($"{chunksPath} has no chunks.");
        }

        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(dbPath))!);
        string building = dbPath + ".building";
        File.Delete(building);
        var embedSeconds = new Dictionary<string, double>(StringComparer.Ordinal);
        using (var db = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = building, Pooling = false }.ToString()))
        {
            db.Open();
            Execute(db, """
                PRAGMA journal_mode = OFF;
                PRAGMA synchronous = OFF;
                CREATE TABLE meta(key TEXT PRIMARY KEY, value TEXT NOT NULL);
                CREATE TABLE chunks(n INTEGER PRIMARY KEY, id TEXT NOT NULL UNIQUE, jurisdiction TEXT, code TEXT, discipline TEXT,
                    chapter TEXT, section TEXT, provisions TEXT, page_start INTEGER, page_end INTEGER, source_file TEXT, source_url TEXT, text TEXT NOT NULL);
                CREATE VIRTUAL TABLE chunks_fts USING fts5(text, section, provisions, content='chunks', content_rowid='n', tokenize='porter unicode61');
                CREATE TABLE vectors(model TEXT NOT NULL, n INTEGER NOT NULL, v BLOB NOT NULL, PRIMARY KEY(model, n));
                """);

            using (SqliteTransaction tx = db.BeginTransaction())
            {
                using SqliteCommand insert = db.CreateCommand();
                insert.Transaction = tx;
                insert.CommandText = """
                    INSERT INTO chunks(n, id, jurisdiction, code, discipline, chapter, section, provisions, page_start, page_end, source_file, source_url, text)
                    VALUES ($n, $id, $j, $code, $d, $ch, $s, $p, $ps, $pe, $sf, $su, $t)
                    """;
                string[] names = ["$n", "$id", "$j", "$code", "$d", "$ch", "$s", "$p", "$ps", "$pe", "$sf", "$su", "$t"];
                foreach (string name in names)
                {
                    insert.Parameters.Add(new SqliteParameter { ParameterName = name });
                }

                for (int i = 0; i < chunks.Count; i++)
                {
                    CodeChunk c = chunks[i];
                    object[] values = [i, c.Id, c.Jurisdiction, c.Code, c.Discipline, c.Chapter, c.Section, string.Join(' ', c.Provisions), c.PageStart, c.PageEnd, c.SourceFile, c.SourceUrl, c.Text];
                    for (int v = 0; v < values.Length; v++)
                    {
                        insert.Parameters[v].Value = values[v];
                    }

                    insert.ExecuteNonQuery();
                }

                tx.Commit();
            }

            Execute(db, "INSERT INTO chunks_fts(chunks_fts) VALUES('rebuild');");
            progress?.Invoke($"{chunks.Count} chunks and the keyword index written ({clock.Elapsed.TotalSeconds:0.0} s)");

            foreach (IEmbedder embedder in embedders)
            {
                var embedClock = Stopwatch.StartNew();
                EmbeddingProfile profile = EmbeddingProfile.For(embedder.Model);
                using SqliteTransaction tx = db.BeginTransaction();
                using SqliteCommand insert = db.CreateCommand();
                insert.Transaction = tx;
                insert.CommandText = "INSERT INTO vectors(model, n, v) VALUES ($m, $n, $v)";
                insert.Parameters.AddWithValue("$m", embedder.Model);
                SqliteParameter n = insert.Parameters.Add("$n", SqliteType.Integer);
                SqliteParameter blob = insert.Parameters.Add("$v", SqliteType.Blob);
                for (int start = 0; start < chunks.Count; start += Batch)
                {
                    string[] texts = chunks.Skip(start).Take(Batch).Select(c => profile.DocumentPrefix + c.Text).ToArray();
                    float[][] vectors = await embedder.EmbedAsync(texts, cancellationToken).ConfigureAwait(false);
                    if (vectors.Length != texts.Length)
                    {
                        throw new InvalidOperationException($"{embedder.Model} returned {vectors.Length} vectors for {texts.Length} texts.");
                    }

                    for (int i = 0; i < vectors.Length; i++)
                    {
                        n.Value = start + i;
                        blob.Value = MemoryMarshal.AsBytes(vectors[i].AsSpan()).ToArray();
                        insert.ExecuteNonQuery();
                    }

                    if ((start / Batch) % 50 == 49)
                    {
                        progress?.Invoke($"{embedder.Model}: {start + vectors.Length} of {chunks.Count} ({embedClock.Elapsed.TotalSeconds:0} s)");
                    }
                }

                tx.Commit();
                embedSeconds[embedder.Model] = embedClock.Elapsed.TotalSeconds;
                progress?.Invoke($"{embedder.Model}: {chunks.Count} embeddings in {embedClock.Elapsed.TotalSeconds:0.0} s");
            }

            using SqliteCommand meta = db.CreateCommand();
            meta.CommandText = "INSERT INTO meta(key, value) VALUES ('models', $m), ('chunks_path', $c), ('built', $b), ('chunks', $k)";
            meta.Parameters.AddWithValue("$m", string.Join('\n', embedders.Select(e => e.Model)));
            meta.Parameters.AddWithValue("$c", System.IO.Path.GetFullPath(chunksPath));
            meta.Parameters.AddWithValue("$b", DateTimeOffset.Now.ToString("O"));
            meta.Parameters.AddWithValue("$k", chunks.Count.ToString(System.Globalization.CultureInfo.InvariantCulture));
            meta.ExecuteNonQuery();
            Execute(db, "VACUUM;");
        }

        File.Move(building, dbPath, overwrite: true);
        return new IndexBuild(dbPath, chunks.Count, embedders.Select(e => e.Model).ToList(), embedSeconds, clock.Elapsed.TotalSeconds, new FileInfo(dbPath).Length);
    }

    /// <summary>Opens a built index (read only); null when there is none at <paramref name="dbPath"/>.</summary>
    /// <param name="embedderFor">Makes the query embedder for a model (default: Ollama).</param>
    public static CodeIndex? Open(string dbPath, Func<string, IEmbedder>? embedderFor = null)
    {
        if (!File.Exists(dbPath))
        {
            return null;
        }

        var db = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = dbPath, Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString());
        db.Open();
        var chunks = new List<CodeChunk>();
        using (SqliteCommand read = db.CreateCommand())
        {
            read.CommandText = "SELECT id, jurisdiction, code, discipline, chapter, section, provisions, page_start, page_end, source_file, source_url, text FROM chunks ORDER BY n";
            using SqliteDataReader r = read.ExecuteReader();
            while (r.Read())
            {
                string provisions = r.GetString(6);
                chunks.Add(new CodeChunk(r.GetString(0), r.GetString(1), r.GetString(2), r.GetString(3), r.GetString(4), r.GetString(5),
                    provisions.Length == 0 ? [] : provisions.Split(' '), r.GetInt32(7), r.GetInt32(8), r.GetString(9), r.GetString(10), r.GetString(11)));
            }
        }

        using SqliteCommand models = db.CreateCommand();
        models.CommandText = "SELECT value FROM meta WHERE key = 'models'";
        string list = models.ExecuteScalar() as string ?? "";
        return new CodeIndex(db, chunks, list.Split('\n', StringSplitOptions.RemoveEmptyEntries), embedderFor ?? (m => new OllamaEmbedder(m)));
    }

    /// <summary>The best <paramref name="top"/> chunks for <paramref name="query"/>.</summary>
    /// <param name="model">The embedding model (default: the index's first).</param>
    public async Task<CodeSearch> SearchAsync(string query, CodeFilter? filter = null, int top = Top, SearchMode mode = SearchMode.Hybrid, string? model = null, CancellationToken cancellationToken = default)
    {
        filter ??= new CodeFilter();
        IReadOnlyList<int> keyword = mode == SearchMode.Vector ? [] : Keyword(query, filter, Candidates);
        if (mode == SearchMode.Keyword)
        {
            return new CodeSearch(keyword.Take(top).Select(i => _chunks[i]).ToList());
        }

        IReadOnlyList<int> vector;
        string? warning = null;
        try
        {
            vector = await VectorAsync(query, filter, Candidates, model ?? DefaultModel, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (mode == SearchMode.Hybrid && ex is HttpRequestException or InvalidOperationException or TaskCanceledException && !cancellationToken.IsCancellationRequested)
        {
            vector = [];
            warning = $"Keyword search only: embeddings unavailable ({ex.Message}).";
        }

        IReadOnlyList<int> ranked = mode == SearchMode.Vector ? vector : RankFusion.Merge(keyword, vector, i => i.ToString(System.Globalization.CultureInfo.InvariantCulture));
        return new CodeSearch(ranked.Take(top).Select(i => _chunks[i]).ToList(), warning);
    }

    /// <summary>The chunks of a section or provision ("1011.5.2", "1011", "28-105.1"), in document order.</summary>
    public IReadOnlyList<CodeChunk> Section(string number, CodeFilter? filter = null)
    {
        string n = number.Trim().TrimStart('§').Trim();
        filter ??= new CodeFilter();
        return _chunks.Where(c => filter.Allows(c) && c.Provisions.Any(p => p.Equals(n, StringComparison.OrdinalIgnoreCase) || p.StartsWith(n + ".", StringComparison.OrdinalIgnoreCase)))
            .ToList();
    }

    public CodeChunk? Chunk(string id) => _chunks.FirstOrDefault(c => c.Id == id);

    public void Dispose()
    {
        lock (_gate)
        {
            _db.Dispose();
            foreach (IEmbedder embedder in _embedders.Values)
            {
                (embedder as IDisposable)?.Dispose();
            }
        }
    }

    private List<int> Keyword(string query, CodeFilter filter, int count)
    {
        string? match = FtsQuery.From(query);
        if (match is null)
        {
            return [];
        }

        bool filtered = filter.Code is not null || filter.Discipline is not null;
        var found = new List<int>();
        lock (_gate)
        {
            using SqliteCommand search = _db.CreateCommand();
            // Section headings and provision numbers weigh more than body text
            search.CommandText = "SELECT rowid FROM chunks_fts WHERE chunks_fts MATCH $q ORDER BY bm25(chunks_fts, 1.0, 2.0, 4.0) LIMIT $limit";
            search.Parameters.AddWithValue("$q", match);
            search.Parameters.AddWithValue("$limit", filtered ? count * 20 : count);
            using SqliteDataReader r = search.ExecuteReader();
            while (r.Read() && found.Count < count)
            {
                int n = r.GetInt32(0);
                if (filter.Allows(_chunks[n]))
                {
                    found.Add(n);
                }
            }
        }

        return found;
    }

    private async Task<List<int>> VectorAsync(string query, CodeFilter filter, int count, string? model, CancellationToken cancellationToken)
    {
        if (model is null)
        {
            throw new InvalidOperationException("The index has no embeddings.");
        }

        float[][] vectors = Vectors(model);
        IEmbedder embedder;
        lock (_gate)
        {
            if (!_embedders.TryGetValue(model, out embedder!))
            {
                embedder = _embedderFor(model);
                _embedders[model] = embedder;
            }
        }

        float[] q = (await embedder.EmbedAsync([EmbeddingProfile.For(model).QueryPrefix + query], cancellationToken).ConfigureAwait(false))[0];
        var best = new PriorityQueue<int, float>(count + 1);
        for (int i = 0; i < vectors.Length; i++)
        {
            if (!filter.Allows(_chunks[i]))
            {
                continue;
            }

            float score = VectorMath.Dot(q, vectors[i]);
            best.Enqueue(i, score);
            if (best.Count > count)
            {
                best.Dequeue();
            }
        }

        var result = new List<(int N, float Score)>();
        while (best.TryDequeue(out int n, out float score))
        {
            result.Add((n, score));
        }

        return result.OrderByDescending(r => r.Score).Select(r => r.N).ToList();
    }

    private float[][] Vectors(string model)
    {
        lock (_gate)
        {
            if (_vectors.TryGetValue(model, out float[][]? cached))
            {
                return cached;
            }

            var vectors = new float[_chunks.Count][];
            using SqliteCommand read = _db.CreateCommand();
            read.CommandText = "SELECT n, v FROM vectors WHERE model = $m";
            read.Parameters.AddWithValue("$m", model);
            using SqliteDataReader r = read.ExecuteReader();
            int found = 0;
            while (r.Read())
            {
                vectors[r.GetInt32(0)] = MemoryMarshal.Cast<byte, float>((byte[])r.GetValue(1)).ToArray();
                found++;
            }

            if (found != _chunks.Count)
            {
                throw new InvalidOperationException($"The index has {found} embeddings from {model} for {_chunks.Count} chunks; rebuild it with --build-index.");
            }

            _vectors[model] = vectors;
            return vectors;
        }
    }

    private static void Execute(SqliteConnection db, string sql)
    {
        using SqliteCommand command = db.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }
}
