using System.IO;
using ParameterSyncPro.Models;
using TroyBimTools.Common;

namespace ParameterSyncPro.Services;

/// <summary>Saves and loads mapping profiles as JSON files (F10); the default folder is per user.</summary>
public sealed class ProfileStore
{
    /// <summary>%APPDATA%\TroyBimTools\ParameterSyncPro\profiles, created when first used.</summary>
    public static string DefaultFolder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        BrandInfo.AppDataFolderName, "ParameterSyncPro", "profiles");

    public void Save(string path, MappingProfile profile)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, profile.ToJson());
    }

    public MappingProfile Load(string path) => MappingProfile.FromJson(File.ReadAllText(path));
}
