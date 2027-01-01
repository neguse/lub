using Lub;
using Lubx;
using TinySystem;

// How the hall, the pins and the ball look: the light of Renderer3d, and in smooth things the lamps of the hall as a mirror shows them.
static class Surface
{
    // The veins of the ball, by the place on it.
    static Vec3 Veins(Vec3 local)
    {
        var at = local / Ball.Radius;
        var vein = Math.Pow(0.5f + 0.5f * Math.Sin(at.X * 15 + at.Y * 9 + 3 * Math.Sin(at.Z * 7)), 5);
        return new Vec3(0.10f, 0.23f, 0.43f) + new Vec3(0.22f, 0.40f, 0.34f) * vein;
    }

    static float Frac(float x) => x - Math.Floor(x);

    // The color of a pixel. With isMarble, light veins go through the dark blue of the ball; the ring has less blue than red, and stays as it is.
    public static Color? Color(Renderer3dLit i, Renderer3dLighting light, bool isMarble)
    {
        var n = i.Normal.Normalize();
        var v = (light.Eye - i.At).Normalize();
        var shadow = Renderer3dPasses.Shadow(i.ToLight, light);
        var color = new Vec3(i.Albedo.R, i.Albedo.G, i.Albedo.B);
        if (isMarble && color.Z > color.X)
        {
            var veins = Veins(i.Local);
            color = new Vec3(Math.Pow(veins.X, 2.2f), Math.Pow(veins.Y, 2.2f), Math.Pow(veins.Z, 2.2f));
        }
        var ambient = light.Ground.Lerp(light.Sky, n.Y * 0.5f + 0.5f) * light.SkyIntensity;
        var diffuse = light.Color * MathUtil.Saturate(n.Dot(light.Toward)) * shadow;
        // The lamp over the pins
        var deckLight = new Vec3(0, 0.57f, 18.30f) - i.At;
        var deckDistance = Math.Max(deckLight.Dot(deckLight), 0.01f);
        diffuse = diffuse + new Vec3(1.6f, 1.4f, 1.1f) * (MathUtil.Saturate(n.Dot(deckLight * (1 / Math.Sqrt(deckDistance)))) / (1 + deckDistance * 2) * MathUtil.Smoothstep(17, 18, i.At.Z));
        // The rows of lamps at the ceiling, where the mirror image of the eye sees them
        var r = (-v).Reflect(n);
        var ceiling = i.At + r * ((4.54f - i.At.Y) / Math.Max(r.Y, 0.001f));
        var across = Math.Abs(Frac(ceiling.X / 2.25f + 0.5f) - 0.5f) * 2.25f;
        var along = Math.Abs(Frac((ceiling.Z - 1) / 5 + 0.5f) - 0.5f) * 5;
        var rough = i.MetalRough.Y;
        var soft = 0.025f + rough * rough * 0.65f;
        var lamps = (1 - MathUtil.Smoothstep(0.135f, 0.135f + soft, across)) * (1 - MathUtil.Smoothstep(1.5f, 1.5f + soft, along))
            * MathUtil.Step(0.01f, r.Y) * MathUtil.Step(Math.Abs(ceiling.X), 5.6f) * MathUtil.Step(-0.5f, ceiling.Z) * MathUtil.Step(ceiling.Z, 17.5f);
        var fresnel = 0.06f + 0.94f * Math.Pow(1 - MathUtil.Saturate(n.Dot(v)), 5);
        var specular = new Vec3(4.8f, 3.8f, 2.5f) * (lamps * fresnel * (1 - MathUtil.Smoothstep(0.35f, 0.55f, rough)));
        var highlight = Math.Pow(MathUtil.Saturate(n.Dot((v + light.Toward).Normalize())), 64);
        specular = specular + light.Color * (highlight * (1 - rough) * 0.3f * shadow);
        var c = color * (ambient + diffuse) + specular;
        return new Color(c.X, c.Y, c.Z, i.Albedo.A);
    }
}
