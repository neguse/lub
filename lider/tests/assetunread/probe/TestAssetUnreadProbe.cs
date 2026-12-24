// The app that TestAssetUnread.cs opens with App.Use. It shows a sound on lider's board.
using Lub;
using LiderCore;

class TestAssetUnreadProbe : IGame
{
    const string Sound = "sound.wav";

    AssetView board = new AssetView { };
    MonoText? mono = null;

    public void Init()
    {
        mono = MonoText.Make("test_asset_unread", "data/UDEVGothic-Regular.ttf", 15, 1);
    }

    public void Frame(float dt)
    {
        if (mono is { } text)
            board.Prepare(Sound, Sound, text);
        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex });
        Gfx.EndPass();
    }
}
