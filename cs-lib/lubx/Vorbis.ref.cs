using Lub;

namespace Lubx;

/// Ogg Vorbis。
static partial class Vorbis
{
    /// file の中身を sample に戻す。
    /// Ogg Vorbis でないか、壊れていれば null。
    public static partial DecodedAudio? Decode(ByteSource file);
}
