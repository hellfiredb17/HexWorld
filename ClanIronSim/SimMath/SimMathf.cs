namespace ClanIronSim.SimMath;

public static class SimMathf
{
    /// <summary>Limits the value to the inclusive range between the minimum and maximum.</summary>
    public static float Clamp(float value, float min, float max)
    {
        if (min > max)
        {
            throw new ArgumentException("Minimum cannot be greater than maximum.", nameof(min));
        }

        return System.Math.Min(System.Math.Max(value, min), max);
    }

    /// <summary>Limits the value to the inclusive range from zero to one.</summary>
    public static float Clamp01(float value)
    {
        return Clamp(value, 0f, 1f);
    }

    /// <summary>Returns whether the absolute difference is within the specified tolerance.</summary>
    public static bool Approximately(float left, float right, float epsilon = SimMathConstants.Epsilon)
    {
        return System.Math.Abs(left - right) <= epsilon;
    }

    /// <summary>Wraps an angle to the interval above minus 180 degrees through 180 degrees.</summary>
    public static float NormalizeAngleDegrees(float degrees)
    {
        float normalized = degrees % 360f;
        if (normalized > 180f)
        {
            normalized -= 360f;
        }
        else if (normalized <= -180f)
        {
            normalized += 360f;
        }

        return normalized;
    }

    /// <summary>Moves the current value toward the target by at most the specified step.</summary>
    public static float MoveTowards(float current, float target, float maxDelta)
    {
        if (maxDelta < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(maxDelta), "Max delta cannot be negative.");
        }

        float delta = target - current;
        if (System.Math.Abs(delta) <= maxDelta)
        {
            return target;
        }

        return current + (System.Math.Sign(delta) * maxDelta);
    }
}
