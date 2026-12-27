using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace QuickCheck;

/// <summary>
/// Stores replay tokens for one property on disk. Set <see cref="CheckOptions.FailureStore"/>
/// to retry failures before generating fresh examples.
/// </summary>
/// <remarks>
/// Each token stores the original seed and run number. A new generator may produce
/// a different value. Use a new property ID to start over. To clear all properties,
/// delete the <c>v1</c> subdirectory of <see cref="DirectoryPath"/>.
/// </remarks>
public sealed record FailureStore
{
    private readonly string _path;

    /// <summary>
    /// Resolves <paramref name="directory"/> against the current working directory without
    /// opening or creating files. Choose a stable, case-sensitive <paramref name="propertyId"/>
    /// unique within that directory.
    /// </summary>
    /// <exception cref="ArgumentException">Either argument is empty or whitespace.</exception>
    public FailureStore(string directory, string propertyId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);
        ArgumentException.ThrowIfNullOrWhiteSpace(propertyId);

        DirectoryPath = Path.GetFullPath(directory);
        PropertyId = propertyId;
        var key = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(propertyId)));
        _path = Path.Combine(DirectoryPath, "v1", key);
    }

    /// <summary>Gets the shared directory's absolute path.</summary>
    public string DirectoryPath { get; }

    /// <summary>Gets the property's case-sensitive ID.</summary>
    public string PropertyId { get; }

    internal IEnumerable<Replay> Read()
    {
        FileInfo[] files;
        try
        {
            files = new DirectoryInfo(_path).GetFiles("*.replay");
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            yield break;
        }

        foreach (var file in files.OrderBy(static file => file.Name, StringComparer.Ordinal))
        {
            var token = Path.GetFileNameWithoutExtension(file.Name).Replace('-', ':');
            if (Replay.TryParse(token, out var replay) && file.Name == FileName(replay) && IsMarker(file))
            {
                yield return replay;
            }
        }
    }

    internal string PathFor(Replay replay) => Path.Combine(_path, FileName(replay));

    internal FailureStoreStatus Save(Replay replay)
    {
        var path = PathFor(replay);

        try
        {
            Directory.CreateDirectory(_path);
            using var marker = File.Open(path, FileMode.CreateNew, FileAccess.Write, FileShare.Read);
            return default;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return Read().Contains(replay) ? default : new FailureStoreStatus(WriteErrorPath: path);
        }
    }

    internal void Forget(Replay replay)
    {
        try
        {
            var file = new FileInfo(PathFor(replay));
            if (IsMarker(file))
            {
                file.Delete();
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Cleanup errors must not fail the check. A later run can retry the token.
        }
    }

    private static bool IsMarker(FileInfo file)
    {
        try
        {
            return file.Exists && file.Length == 0 && !file.Attributes.HasFlag(FileAttributes.ReparsePoint);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static string FileName(Replay replay) =>
        string.Create(CultureInfo.InvariantCulture, $"{replay.Seed}-{replay.Run}.replay");
}
