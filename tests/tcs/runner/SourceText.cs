namespace TcsTests;

record SourceText(string Path, string Text, bool IsLibrary)
{
    public string NameIn(string root) => System.IO.Path.GetRelativePath(root, Path).Replace('\\', '/');
    public bool IsIn(string folder) => Path.Replace('\\', '/').Contains($"/{folder}/");
}
