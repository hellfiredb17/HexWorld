using ClanIronSim.SimMath;

namespace ClanIronSim.World;

public readonly struct HexCoord : IEquatable<HexCoord>
{
    private static readonly HexCoord[] _directions =
    [
        new(1, 0),
        new(1, -1),
        new(0, -1),
        new(-1, 0),
        new(-1, 1),
        new(0, 1)
    ];

    /// <summary>Creates a hex coordinate from axial components.</summary>
    public HexCoord(int q, int r)
    {
        Q = q;
        R = r;
    }

    /// <summary>Creates a hex coordinate from axial components.</summary>
    public HexCoord(SimIntVector2 axial)
        : this(axial.X, axial.Z)
    {
    }

    public int Q { get; }

    public int R { get; }

    public SimIntVector2 Axial => new(Q, R);

    public int S => -Q - R;

    /// <summary>Returns the adjacent hex in the direction indexed from zero through five.</summary>
    public HexCoord Neighbor(int direction)
    {
        if (direction < 0 || direction >= _directions.Length)
        {
            throw new ArgumentOutOfRangeException(nameof(direction), "Hex direction must be between 0 and 5.");
        }

        HexCoord offset = _directions[direction];
        return new HexCoord(Q + offset.Q, R + offset.R);
    }

    /// <summary>Returns the six axial coordinates adjacent to this hex.</summary>
    public IReadOnlyList<HexCoord> Neighbors()
    {
        var neighbors = new HexCoord[_directions.Length];
        for (int i = 0; i < _directions.Length; i++)
        {
            HexCoord offset = _directions[i];
            neighbors[i] = new HexCoord(Q + offset.Q, R + offset.R);
        }

        return neighbors;
    }

    /// <summary>Returns the number of hex steps between the coordinates.</summary>
    public int DistanceTo(HexCoord other)
    {
        return (System.Math.Abs(Q - other.Q)
            + System.Math.Abs(R - other.R)
            + System.Math.Abs(S - other.S)) / 2;
    }

    /// <summary>Returns whether the values compare equal.</summary>
    public bool Equals(HexCoord other)
    {
        return Q == other.Q && R == other.R;
    }

    /// <summary>Returns whether the values compare equal.</summary>
    public override bool Equals(object? obj)
    {
        return obj is HexCoord other && Equals(other);
    }

    /// <summary>Returns a hash code consistent with value equality.</summary>
    public override int GetHashCode()
    {
        unchecked
        {
            return (Q * 397) ^ R;
        }
    }

    /// <summary>Returns whether the two values compare equal.</summary>
    public static bool operator ==(HexCoord left, HexCoord right)
    {
        return left.Equals(right);
    }

    /// <summary>Returns whether the two values differ.</summary>
    public static bool operator !=(HexCoord left, HexCoord right)
    {
        return !left.Equals(right);
    }
}
