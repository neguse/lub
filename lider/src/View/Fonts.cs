// The characters that lider draws, in the densities that it needs. The columns and lines are the same in all of them.
using Lub;

namespace LiderCore;

class Fonts
{
    const string Ttf = "data/UDEVGothic-Regular.ttf";
    const float Px = 15;

    // Px of the display per unit of the coordinates that lub gives (on the web these are CSS px, and the page tells the ratio)
    public float PixelRatio = 1;
    // By density
    Dictionary<int, MonoText> made = [];

    MonoText Of(int density)
    {
        var text = made.GetOrNull(density) ?? MonoText.Make(density == 1 ? "lider_mono" : $"lider_mono_{density}", Ttf, Px, density);
        made[density] = text;
        return text;
    }

    // For what keeps its size on every display
    public MonoText Plain() => Of(1);

    // For what is on the panels: as dense as the display shows them, when it is unrolled
    public MonoText OnPanels(bool unrolled) => Of(unrolled ? PanelView.DensityFor((int)(Gfx.Size().Height * PixelRatio)) : 1);
}
