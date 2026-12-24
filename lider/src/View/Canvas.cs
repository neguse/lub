// Where boards are drawn: the view-projection of the surface they are on, how that surface is seen, and the opacity that everything drawn gets.
using Lub;

namespace LiderCore;

record struct Canvas(Mat4 Vp, ScreenShape Shape, float Opacity);
