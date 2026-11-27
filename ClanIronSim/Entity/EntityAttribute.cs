using System.Globalization;
using System.Text.Json.Serialization;

namespace ClanIronSim.Entity;

public sealed class EntityAttribute
{
    public string Key { get; set; } = string.Empty;

    public string Subtype { get; set; } = string.Empty;

    [JsonConverter(typeof(JsonStringEnumConverter))]
    public EntityAttributeValueKind ValueKind { get; set; } = EntityAttributeValueKind.Text;

    public string Value { get; set; } = string.Empty;

    /// <summary>Returns true and supplies the number when the attribute holds a numeric value.</summary>
    public bool TryGetNumber(out int number)
    {
        number = default;
        return ValueKind == EntityAttributeValueKind.Number
            && int.TryParse(Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out number);
    }

    /// <summary>Returns true and supplies the flag when the attribute holds a Boolean value.</summary>
    public bool TryGetBoolean(out bool value)
    {
        value = default;
        return ValueKind == EntityAttributeValueKind.Boolean
            && bool.TryParse(Value, out value);
    }

    /// <summary>Returns true and supplies the string when the attribute holds a text value.</summary>
    public bool TryGetText(out string value)
    {
        value = Value;
        return ValueKind == EntityAttributeValueKind.Text;
    }
}
