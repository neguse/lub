namespace Lubx;

using Lub;

/// Ogg Vorbis。
static partial class Vorbis
{
    /// file の中身を sample に戻す。
    /// Ogg Vorbis でないか、壊れていれば null。
    public static partial DecodedAudio? Decode(ByteSource file);

    /// file の中身を、音として宣言する。
    /// 長い曲でも、ゲームは止まらない。sample は、宣言した frame から始めて、frame ごとに先頭から少しずつ作る。
    /// `Audio.Play` と `Audio.Voice` は、宣言した frame から使える。sample がまだ無い所に来た音は、できるまで黙って待つ。
    /// key と version は `Audio.UseSound` と同じで、`Audio.KeepSound` でも残せる。
    /// Ogg Vorbis でないか、壊れていれば null。
    public static partial SoundRef? UseSound(string key, ByteSource file, int version);
}
