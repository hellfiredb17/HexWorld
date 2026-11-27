using System.Text.Json.Serialization;

namespace ClanIronSim.SimMath;

public readonly struct SimVector2
{
    /// <summary>Creates a vector from its X and Z components.</summary>
    [JsonConstructor]
    public SimVector2(float x, float z)
    {
        X = x;
        Z = z;
    }

    public float X { get; }

    public float Z { get; }

    public float Length => (float)System.Math.Sqrt((X * X) + (Z * Z));

    public static SimVector2 Zero => new(0, 0);

    public static SimVector2 Forward => new(0, 1);

    /// <summary>Returns a vector of unit length in the same direction, or zero for a zero vector.</summary>
    public SimVector2 Normalize()
    {
        float length = Length;
        if (length <= 0)
        {
            return Zero;
        }

        return new SimVector2(X / length, Z / length);
    }

    /// <summary>Returns the dot product with the other vector.</summary>
    public float Dot(SimVector2 other)
    {
        return (X * other.X) + (Z * other.Z);
    }

    /// <summary>Returns the signed two-dimensional cross product with the other vector.</summary>
    public float Cross(SimVector2 other)
    {
        return (X * other.Z) - (Z * other.X);
    }

    /// <summary>Returns the straight-line distance to the other vector.</summary>
    public float DistanceTo(SimVector2 other)
    {
        return Subtract(other).Length;
    }

    /// <summary>Returns the unsigned angle between the vectors in degrees.</summary>
    public float AngleToDegrees(SimVector2 other)
    {
        SimVector2 from = Normalize();
        SimVector2 to = other.Normalize();
        if (from.Length <= SimMathConstants.Epsilon || to.Length <= SimMathConstants.Epsilon)
        {
            return 0f;
        }

        float dot = SimMathf.Clamp(from.Dot(to), -1f, 1f);
        return (float)System.Math.Acos(dot) * SimMathConstants.RadiansToDegrees;
    }

    /// <summary>Returns the signed angle from this vector to the other in degrees.</summary>
    public float SignedAngleToDegrees(SimVector2 other)
    {
        SimVector2 from = Normalize();
        SimVector2 to = other.Normalize();
        if (from.Length <= SimMathConstants.Epsilon || to.Length <= SimMathConstants.Epsilon)
        {
            return 0f;
        }

        float angle = (float)System.Math.Atan2(from.Cross(to), from.Dot(to))
            * SimMathConstants.RadiansToDegrees;
        return SimMathf.NormalizeAngleDegrees(angle);
    }

    /// <summary>Returns the vector rotated through the specified angle.</summary>
    public SimVector2 RotateDegrees(float degrees)
    {
        float radians = degrees * SimMathConstants.DegreesToRadians;
        float cos = (float)System.Math.Cos(radians);
        float sin = (float)System.Math.Sin(radians);
        return new SimVector2(
            (X * cos) - (Z * sin),
            (X * sin) + (Z * cos));
    }

    /// <summary>Returns the component-wise sum of the two vectors.</summary>
    public SimVector2 Add(SimVector2 other)
    {
        return new SimVector2(X + other.X, Z + other.Z);
    }

    /// <summary>Returns the component-wise difference between the vectors.</summary>
    public SimVector2 Subtract(SimVector2 other)
    {
        return new SimVector2(X - other.X, Z - other.Z);
    }

    /// <summary>Returns a vector with each component scaled by the factor.</summary>
    public SimVector2 Multiply(float scalar)
    {
        return new SimVector2(X * scalar, Z * scalar);
    }

    /// <summary>Returns the component-wise sum of the two vectors.</summary>
    public static SimVector2 operator +(SimVector2 left, SimVector2 right)
    {
        return left.Add(right);
    }

    /// <summary>Returns the component-wise difference between the vectors.</summary>
    public static SimVector2 operator -(SimVector2 left, SimVector2 right)
    {
        return left.Subtract(right);
    }

    /// <summary>Returns a vector with each component scaled by the factor.</summary>
    public static SimVector2 operator *(SimVector2 vector, float scalar)
    {
        return vector.Multiply(scalar);
    }

    /// <summary>Returns a vector with each component scaled by the factor.</summary>
    public static SimVector2 operator *(float scalar, SimVector2 vector)
    {
        return vector.Multiply(scalar);
    }
}
