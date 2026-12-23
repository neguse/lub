namespace TinySystem;

static partial class Console
{
    /// `text` と改行を UTF-8 で書き出す。改行は、どの OS でも LF の 1 バイトである。
    public static partial void WriteLine(string text);
}
