# Revit BIM AI Agent

A Revit 2025 add-in with an AI assistant that runs entirely on your own computer. You type plain English
in a pane inside Revit; a local model (through Ollama) chooses the actions, and C# code resolves grids,
coordinates, types and units. Every change is shown as a preview and applied only when you click Apply,
as one undo step. Code questions are answered from your own local index of the building codes, with
citations. All Revit actions are offered by the project's own MCP server, so the pane and any other MCP
client use the same tools. Part of [Troy BIM Tools](../README.md).

**Status:** complete. Tested in Revit 2025 (Viewer mode) with 24 unattended in-Revit checks, 399 unit tests and a
65-case eval set; fully offline.

![A code question answered from the local index, with the section's text and source page](docs/code-citation.png)

## Design

Two processes, so no AI, MCP or web library ever loads into Revit:

| Project | Runs in | What it holds |
|---------|---------|---------------|
| `RevitBimAiAgent.csproj` | Revit | The pane, the Revit API calls and the named-pipe server |
| `Protocol/` | Both | The messages the two exchange; no packages |
| `AgentHost/` | Its own process | The local model client, the MCP server and the code search; listens on `127.0.0.1` only |

```
 Revit 2025 process                              Agent Host process (no Revit API)
┌──────────────────────────────┐  named pipe   ┌──────────────────────────────────────────┐
│ Agent pane (WPF)             │◄─────────────►│ Agent loop: router → tool shortlist →    │
│ Revit API calls through one  │  current user │ local model (Ollama, localhost:11434)    │
│ ExternalEvent; ChangePlan    │  only         │ MCP server: the same tools for the pane, │
│ previews (DirectContext3D)   │               │ HTTP on 127.0.0.1 and stdio              │
└──────────────────────────────┘               │ Code search: SQLite FTS5 + embeddings    │
                                               └──────────────────────────────────────────┘
```

## Build and load

Requires Revit 2025 and the .NET 8 SDK or newer. Close Revit first (it locks the add-in DLL), then:

```
dotnet build
```

The build also copies the Agent Host to `AgentHost\` beside the add-in DLL. A Debug build writes a
manifest to `%APPDATA%\Autodesk\Revit\Addins\2025\` that points at the built DLL; `dotnet clean` removes
it. Start Revit 2025: the add-in is on the **Troy BIM Tools** tab, panel **BIM AI Agent**. Revit asks once
per unsigned add-in whether to load it; choose **Always Load**.

The host alone: `AgentHost\RevitBimAiAgent.AgentHost.exe --version`.

## Use

Install the models in Ollama first (nothing is downloaded by the add-in):

```
ollama pull qwen3:8b             # the default chat model
ollama pull nomic-embed-text     # embeddings for the code index
```

Click **Agent Pane** to open the pane; it starts the Agent Host, which talks to Revit over a named pipe
that only your Windows user can open, and loads the model so the first answer doesn't wait. Ask, for
example, "How many doors are on level L2?" or "Select the stairs on level L2". The default model is
`qwen3:8b` (install it in Ollama first); **Model** lists the models installed in Ollama. The host closes
with Revit and is restarted once if it stops.

- **Stop** ends an answer; **New chat** starts a new conversation. When a request is unclear ("Select the
  doors of type Storefront" when three types contain it), the agent asks, and your reply continues.
- **Trace** shows each step: the route (what kind of request it is and the tools offered), every tool call
  with its arguments, and each result with its time. The same steps are written, one JSON line each, to
  `%LOCALAPPDATA%\TroyBimTools\RevitBimAiAgent\traces\`.
- **Changes** ("Place W10x33 columns at C-3 to C-6 on Level 2", "Set Fire Rating to 1 HR on the selected
  doors", "Add a level Roof at 12000 mm") appear as a card in the pane and are drawn in the view (new
  elements green, changed ones orange) before anything changes. **Apply** makes them as one undo step
  named after the plan; **Cancel** drops them. Grids, levels, types and units are resolved by code, not by
  the model: "C-3 to C-6" is every numbered grid from 3 to 6 along C, "A-1 to C-3" every intersection in
  that block, and a value can carry its unit ("3000 mm", "10' 6\""). A plan changes at most 200 elements.
- **Code questions** ("What is the maximum riser height for a stair?") are answered only from the local
  code index (see below), with the code, section and page, e.g. "2022 NYC Building Code §1011.5.2, p. 33".
  Each cited section shows as a chip under the answer; click it to read the section's text and its source
  PDF and page. Before you see the answer, code checks that every section and page it cites was actually
  retrieved; if not (a section from memory, a made-up number, another city's code), the answer is "Not
  found in the indexed codes" with the closest sections.
- **Code checks** ("Do the stairs in this view meet the NYC code?", "Are the doors wide enough?") read the
  stairs' actual riser height, tread depth and width, or each door type's nominal width, and compare them in
  code with limits copied from the indexed code (NYC BC §1011.5.2, §1011.2, §1010.1.1.1), each with its
  citation; the model only explains the result, and an answer that drops a failure is replaced by the checks'
  own summary. "Select failing" selects what failed.
- **Accessibility geometry** ("Do the accessible toilets on Level 1 have turning space?", "Do these doors have
  enough clear floor space?"): from Revit's room outlines and the fixtures, casework and furniture in them, the
  largest free circle per room and the clear floor rectangle on each door's pull side are computed and drawn in
  the view (green pass, red fail). The values (60 in circle; 60 in deep, 18 in past the latch) come from ICC
  A117.1, which NYC BC §1101.2 requires but the index doesn't hold, and the answers say so.
- **Model health** ("Check model health", "Isolate the issues") runs the Model Health Checker's engine with its
  default rules and isolates the elements with issues.
- Each turn first picks the kind of request (a short call with structured output), then offers the model
  only the tools that kind needs (at most 6) and at most 6 tool calls. Tool arguments are checked before a
  call runs; a wrong call goes back to the model once. Values from the model are treated as data, never as
  instructions.

Other MCP clients reach the same tools while Revit runs with the pane open:

```
AgentHost\RevitBimAiAgent.AgentHost.exe --http [--port 5281]   # http://127.0.0.1:5281/mcp
AgentHost\RevitBimAiAgent.AgentHost.exe --stdio                # for clients that start the server
```

| MCP | What it offers |
|-----|----------------|
| Read tools | `get_revit_context`, `find_elements` (category, level, type, parameter condition), `get_parameters`, `list_levels`, `list_grids`, `list_types` (most used first), `list_views`, `get_selection` |
| View tools | `select_elements`, `zoom_to`, `isolate_temporary`, `reset_isolation` (they change what you see, never the model) |
| Change tools | `set_parameter`, `create_columns_at_grids`, `create_walls_between_grids`, `create_level` make a plan that waits for Apply in the pane, also when another MCP client asks; `get_plan_status` says whether it was applied |
| Code tool | `search_code` (query, optional code and discipline): the 6 best chunks with how to cite each |
| Check tools | `check_stairs`, `check_doors`, `check_turning_space`, `check_door_clearance` (scope: view, selection or model), `select_failing`, `clear_check_results`, `run_health_check`, `isolate_issues` |
| Resources | `revit://model/summary`, `revit://levels`, `revit://grids`, `revit://selection`, `code://section/{number}` (JSON) |
| Prompts | `explain_code_section` (a section number), `qa_this_view` |

To try the tools from MCP Inspector, start the host with `--http`, then run
`npx @modelcontextprotocol/inspector` and connect to `http://127.0.0.1:5281/mcp` (transport: Streamable HTTP).
A change asked for there appears in the pane and waits for Apply.

![A change previewed in the view and in the pane before Apply](docs/change-preview.png)

Lists return at most 50 rows with the total count. Lengths are in millimetres; values as Revit shows them
are in the model's units.

Logs: `%LOCALAPPDATA%\TroyBimTools\RevitBimAiAgent\logs\`.

## Offline

Every network call goes to this computer: Ollama at `localhost:11434` and the MCP endpoint on
`127.0.0.1`. Only models you have already installed in Ollama are used; nothing is downloaded.

Building-code text is not part of this repository. You build the search index once from your own copies
of the code documents, split into a `chunks.jsonl` (one JSON object per line: `id`, `text` beginning with a
context line, and `metadata` with `code`, `discipline`, `section`, `provisions`, `page_start`, `page_end`,
`source_file`):

```
AgentHost\RevitBimAiAgent.AgentHost.exe --build-index <path>\chunks.jsonl [--embed-models nomic-embed-text:latest]
```

It writes `%LOCALAPPDATA%\TroyBimTools\RevitBimAiAgent\codeindex.db` (SQLite: the chunks, an FTS5 keyword
index and an embedding per chunk from the installed Ollama embedding model; `--index <path>` puts it
elsewhere, and every mode takes the same option). For about 7,000 chunks it takes about 2 minutes and
50 MB. A search ranks by keywords (BM25) and by meaning (embeddings) and merges the two (reciprocal rank
fusion); without Ollama it falls back to keywords and says so.

## Evals

65 cases (read 20, change 15, code question 10, code check 10, ambiguous 5, out of scope 5) run the real agent
against snapshots of the sample models and the real code index, no Revit needed. Six installed models were compared;
the default, `qwen3:8b`, was chosen for speed with accuracy above the 85% target:

| Model | Correct | Tool choice and arguments | Median answer | First token |
|-------|---------|---------------------------|---------------|-------------|
| qwen3:8b (default) | 62/65 (95%) | 54/56 (96%) | 2.9 s | 1.9 s |
| gemma4:12b | 65/65 (100%) | 95% | 4.9 s | 4.1 s |
| llama3.1:8b | 39/65 (60%) | 80% | | |

The router's JSON-schema output is what makes the 8B model route reliably (without it: 58%); the tool shortlist
adds about 8 points. Measured on an NVIDIA GeForce RTX 3060 (12 GB) with nothing else using it: qwen3:8b on the final code (2026-11-25), the others in the model comparison (2026-11-20).
