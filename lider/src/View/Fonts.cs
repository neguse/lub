// The characters that lider draws, in the densities that it needs. The columns and lines are the same in all of them.
using Lub;

namespace LiderCore;

class Fonts
{
    const string Ttf = "data/UDEVGothic-Regular.ttf";
    const float Px = 15;
    const float SmallPx = 10.5f;

    // By density
    Dictionary<int, MonoText> made = [];
    Dictionary<int, MonoText> small = [];

    MonoText Of(int density)
    {
        var text = made.GetOrNull(density) ?? MonoText.Make(density == 1 ? "lider_mono" : $"lider_mono_{density}", Ttf, Px, density);
        made[density] = text;
        return text;
    }

    // For the numbers along the scale of a handle, as dense as OnPanels
    public MonoText Small(bool unrolled)
    {
        var density = OnPanels(unrolled).Density;
        var text = small.GetOrNull(density) ?? MonoText.Make($"lider_small_{density}", Ttf, SmallPx, density);
        small[density] = text;
        return text;
    }

    // For what keeps its size on every display
    public MonoText Plain() => Of(1);

    // For what is on the panels: as dense as the display shows them, when it is unrolled
    public MonoText OnPanels(bool unrolled) => Of(unrolled ? PanelView.DensityFor(Gfx.Size().Height) : 1);
}
