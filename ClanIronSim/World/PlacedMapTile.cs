using ClanIronSim.SimMath;

namespace ClanIronSim.World;

public readonly struct PlacedMapTile : IEquatable<PlacedMapTile>
{
    /// <summary>Associates a map tile with a specific section placement.</summary>
    public PlacedMapTile(PlacedMapSection section, MapTile tile)
    {
        Section = section;
        Tile = tile;
    }

    public PlacedMapSection Section { get; }

    public MapTile Tile { get; }

    public SimIntVector2 GridPosition => Tile?.GridPosition ?? SimIntVector2.Zero;

    public SimVector2 WorldPosition => Tile?.WorldPosition ?? SimVector2.Zero;

    public SimVector2 WorldCenter => Tile?.WorldCenter ?? SimVector2.Zero;

    /// <summary>Returns whether the values compare equal.</summary>
    public bool Equals(PlacedMapTile other)
    {
        return ReferenceEquals(Section, other.Section)
            && ReferenceEquals(Tile, other.Tile);
    }

    /// <summary>Returns whether the values compare equal.</summary>
    public override bool Equals(object? obj)
    {
        return obj is PlacedMapTile other && Equals(other);
    }

    /// <summary>Returns a hash code consistent with value equality.</summary>
    public override int GetHashCode()
    {
        unchecked
        {
            return ((Section is null ? 0 : Section.GetHashCode()) * 397)
                ^ (Tile is null ? 0 : Tile.GetHashCode());
        }
    }

    /// <summary>Returns whether the two values compare equal.</summary>
    public static bool operator ==(PlacedMapTile left, PlacedMapTile right)
    {
        return left.Equals(right);
    }

    /// <summary>Returns whether the two values differ.</summary>
    public static bool operator !=(PlacedMapTile left, PlacedMapTile right)
    {
        return !left.Equals(right);
    }
}
