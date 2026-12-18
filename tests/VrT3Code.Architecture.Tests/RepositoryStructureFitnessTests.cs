using Xunit;

namespace VrT3Code.Architecture.Tests;

/// <summary>
/// Enforces repository-wide structural cleanliness gates:
/// - Max 850 lines of code per file
/// - Max 7 files per folder (preventing flat file dumpsters and god folders)
/// </summary>
public sealed class RepositoryStructureFitnessTests
{
    private const int MaxLinesPerFile = 850;
    private const int MaxFilesPerFolder = 7;

    private static readonly HashSet<string> ExcludedDirs = new(StringComparer.OrdinalIgnoreCase)
    {
        ".git",
        "bin",
        "obj",
        "artifacts",
        "publish",
        "TestResults",
        ".vs",
        ".idea",
    };

    private static readonly HashSet<string> BinaryExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".dll",
        ".exe",
        ".png",
        ".ico",
        ".zip",
        ".pdb",
    };

    [Fact]
    public void EveryFolderHasAtMostSevenFilesAndEveryFileHasAtMost850Lines()
    {
        string repoRoot = LocateRepoRoot();
        var violations = new List<string>();

        foreach (string dir in EnumerateCheckedDirectories(repoRoot))
        {
            string[] files = Directory.GetFiles(dir)
                .Where(f => !Path.GetFileName(f).Equals(".DS_Store", StringComparison.OrdinalIgnoreCase))
                .ToArray();

            if (files.Length > MaxFilesPerFolder)
            {
                string relDir = Path.GetRelativePath(repoRoot, dir);
                violations.Add($"Folder exceeds max {MaxFilesPerFolder} files ({files.Length}): {relDir}");
            }

            foreach (string file in files)
            {
                if (BinaryExtensions.Contains(Path.GetExtension(file)))
                {
                    continue;
                }

                int lineCount = File.ReadLines(file).Count();
                if (lineCount > MaxLinesPerFile)
                {
                    string relFile = Path.GetRelativePath(repoRoot, file);
                    violations.Add($"File exceeds max {MaxLinesPerFile} LOC ({lineCount}): {relFile}");
                }
            }
        }

        Assert.True(violations.Count == 0, "Architecture violations detected:\n" + string.Join('\n', violations));
    }

    internal static string LocateRepoRoot()
    {
        string? dir = AppContext.BaseDirectory;
        while (!string.IsNullOrEmpty(dir))
        {
            if (File.Exists(Path.Combine(dir, "VrT3CodeController.sln")))
            {
                return dir;
            }

            dir = Directory.GetParent(dir)?.FullName;
        }

        throw new InvalidOperationException("Could not locate repository root containing VrT3CodeController.sln.");
    }

    private static IEnumerable<string> EnumerateCheckedDirectories(string root)
    {
        var stack = new Stack<string>();
        stack.Push(root);

        while (stack.Count > 0)
        {
            string current = stack.Pop();
            yield return current;

            foreach (string child in Directory.GetDirectories(current))
            {
                string name = Path.GetFileName(child);
                if (!ExcludedDirs.Contains(name))
                {
                    stack.Push(child);
                }
            }
        }
    }
}
