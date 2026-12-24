using Lub;

// What the camera sees. Fov is the angle from top to bottom.
record struct Shot(Vec3 Eye, Vec3 Target, float Fov);

// Chooses the picture as on television. It cuts from one place to the next, and moves only after a home run.
class Director
{
    public Shot Shot = PitchShot;
    // Holds the picture of a throw to first base until the call
    bool showsFirstBase = false;
    bool followsHomeRun = false;

    static readonly Shot PitchShot = new Shot(new Vec3(2.8f, 2.6f, -5.2f), new Vec3(-0.1f, 1.1f, 5), MathUtil.Radians(46));
    static readonly Shot BatterShot = new Shot(new Vec3(2.1f, 1.5f, 3.6f), new Vec3(-0.65f, 1.1f, 0), MathUtil.Radians(37));

    public void Tick(Match match, float dt)
    {
        // A foul stays in the picture of the pitch, and so does the first moment of every hit
        if (match.Play is not { } play || play.Phase == Phase.Foul || play.Time <= 0.18f)
        {
            showsFirstBase = false;
            followsHomeRun = false;
            var showsBatter = match.Stage == Stage.BetweenPitches && match.Batter.AtPlate && match.Board.Outs < 3;
            Shot = showsBatter ? BatterShot : PitchShot;
        }
        else if (match.Ball.OverFence && play.Time >= play.HomeRunTime + 1 && match.Runners.Batter is { } batter)
        {
            Shot = Follow(batter, dt);
            showsFirstBase = false;
            followsHomeRun = true;
        }
        else if (play.Phase == Phase.Throwing && !showsFirstBase)
        {
            Shot = ShowThrow(match, play);
            showsFirstBase = true;
        }
        else if (!showsFirstBase)
        {
            Shot = ShowField(play);
        }
    }

    // Runs around the bases with him, and swings to his other side at every base.
    Shot Follow(Runner runner, float dt)
    {
        var last = Math.Min(runner.Base, 3);
        var forward = (Field.Base(last + 1) - Field.Base(last)).Normalize();
        var offset = forward * 3.3f - new Vec3(forward.Z, 0, -forward.X) * 4.4f + new Vec3(0, 0.8f, 0);
        if (followsHomeRun)
            offset = (Shot.Eye - Shot.Target).Lerp(offset, Math.Min(1, dt * 4)).Normalize() * offset.Length();
        var target = runner.At with { Y = 1 };
        return new Shot(target + offset, target, MathUtil.Radians(34));
    }

    // The one who throws, the one who catches and the runner, all from head to foot.
    static Shot ShowThrow(Match match, Play play)
    {
        var first = Field.Base(1);
        List<Vec3> places = [play.ThrowFrom.Ground(), first];
        if (match.Fielders.Cover is { } receiver) places.Add(receiver.At);
        if (match.Runners.Batter is { } runner) places.Add(runner.At);
        var low = first;
        var high = first;
        foreach (var place in places)
        {
            low = low.Min(place);
            high = high.Max(place);
        }
        var target = ((low + high) * 0.5f) with { Y = 1.1f };
        // Back along this way until everyone is inside of the picture. right and up are the ones of the camera.
        var back = new Vec3(0.575f, 0.287f, -0.766f);
        var right = new Vec3(0.8f, 0, 0.6f);
        var up = new Vec3(-0.172f, 0.958f, 0.230f);
        var distance = 7f;
        foreach (var place in places)
        {
            List<float> heights = [0, 3.5f];
            foreach (var height in heights)
            {
                var from = place with { Y = height } - target;
                distance = Math.Max(distance, from.Dot(back) + (Math.Abs(from.Dot(right)) + 1) / 0.61f);
                distance = Math.Max(distance, from.Dot(back) + Math.Abs(from.Dot(up)) / 0.30f);
            }
        }
        return new Shot(target + back * distance, target, MathUtil.Radians(44));
    }

    // From above, so that the ball, first base and every base with a runner are in it.
    static Shot ShowField(Play play)
    {
        var x = Math.Clamp(play.Landing.X, -55, 55);
        var z = Math.Clamp(play.Landing.Z, 0, Field.FenceRadius);
        var left = Math.Min(-4, x - 5);
        var right = Math.Max(Field.BaseOffset + 4, x + 5);
        var back = Math.Max(Field.BaseOffset + 4, z + 6);
        if (play.RunnersOn)
        {
            left = Math.Min(left, -Field.BaseOffset - 4);
            back = Math.Max(back, Field.BaseOffset * 2 + 4);
        }
        var span = Math.Max(28, Math.Max((back + 4) * 1.05f, (right - left) * 0.9f));
        var target = new Vec3((left + right) * 0.5f, 0, (back - 4) * 0.5f + 4);
        return new Shot(new Vec3(target.X + 6, span * 0.85f, target.Z - span * 0.9f), target, MathUtil.Radians(50));
    }
}
