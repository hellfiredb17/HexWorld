using System.Text.Json.Serialization;

namespace ClanIronSim.SimMath;

public readonly struct SimIntVector2 : IEquatable<SimIntVector2>
{
    /// <summary>Creates a vector from its X and Z components.</summary>
    [JsonConstructor]
    public SimIntVector2(int x, int z)
    {
        X = x;
        Z = z;
    }

    public int X { get; }

    public int Z { get; }

    public int ManhattanLength => System.Math.Abs(X) + System.Math.Abs(Z);

    public static SimIntVector2 Zero => new(0, 0);

    public static SimIntVector2 One => new(1, 1);

    /// <summary>Returns the component-wise sum of the two vectors.</summary>
    public SimIntVector2 Add(SimIntVector2 other)
    {
        return new SimIntVector2(X + other.X, Z + other.Z);
    }

    /// <summary>Returns the component-wise difference between the vectors.</summary>
    public SimIntVector2 Subtract(SimIntVector2 other)
    {
        return new SimIntVector2(X - other.X, Z - other.Z);
    }

    /// <summary>Returns a vector with each component scaled by the factor.</summary>
    public SimIntVector2 Multiply(int scalar)
    {
        return new SimIntVector2(X * scalar, Z * scalar);
    }

    /// <summary>Returns the sum of the absolute differences in X and Z.</summary>
    public int ManhattanDistanceTo(SimIntVector2 other)
    {
        return System.Math.Abs(X - other.X) + System.Math.Abs(Z - other.Z);
    }

    /// <summary>Returns whether the values compare equal.</summary>
    public bool Equals(SimIntVector2 other)
    {
        return X == other.X && Z == other.Z;
    }

    /// <summary>Returns whether the values compare equal.</summary>
    public override bool Equals(object? obj)
    {
        return obj is SimIntVector2 other && Equals(other);
    }

    /// <summary>Returns a hash code consistent with value equality.</summary>
    public override int GetHashCode()
    {
        unchecked
        {
            return (X * 397) ^ Z;
        }
    }

    /// <summary>Returns the component-wise sum of the two vectors.</summary>
    public static SimIntVector2 operator +(SimIntVector2 left, SimIntVector2 right)
    {
        return left.Add(right);
    }

    /// <summary>Returns the component-wise difference between the vectors.</summary>
    public static SimIntVector2 operator -(SimIntVector2 left, SimIntVector2 right)
    {
        return left.Subtract(right);
    }

    /// <summary>Returns a vector with each component scaled by the factor.</summary>
    public static SimIntVector2 operator *(SimIntVector2 vector, int scalar)
    {
        return vector.Multiply(scalar);
    }

    /// <summary>Returns a vector with each component scaled by the factor.</summary>
    public static SimIntVector2 operator *(int scalar, SimIntVector2 vector)
    {
        return vector.Multiply(scalar);
    }

    /// <summary>Returns whether the two values compare equal.</summary>
    public static bool operator ==(SimIntVector2 left, SimIntVector2 right)
    {
        return left.Equals(right);
    }

    /// <summary>Returns whether the two values differ.</summary>
    public static bool operator !=(SimIntVector2 left, SimIntVector2 right)
    {
        return !left.Equals(right);
    }
}
