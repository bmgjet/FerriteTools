namespace Ferrite;

/// <summary>Where the real-content tests look (they are skipped when no client is there).</summary>
static class TestPaths
{
    /// <summary>The client's data\content folder: FERRITE_CONTENT, else the default Steam install.</summary>
    public static readonly string ContentRoot = Environment.GetEnvironmentVariable("FERRITE_CONTENT")
        ?? @"C:\Program Files (x86)\Steam\steamapps\common\Rust\data\content";

    /// <summary>Overlay output for edit tests: FERRITE_TEST_TMP, else a folder on the content's drive (hardlinks only work
    /// on the same volume).</summary>
    public static readonly string TempRoot = Environment.GetEnvironmentVariable("FERRITE_TEST_TMP")
        ?? Path.Combine(Path.GetPathRoot(Path.GetFullPath(ContentRoot)) ?? ".", "FerriteTools-test-tmp");
}
