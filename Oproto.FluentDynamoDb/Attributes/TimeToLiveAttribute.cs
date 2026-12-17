namespace Oproto.FluentDynamoDb.Attributes;

/// <summary>
/// Marks a DateTime or DateTimeOffset property as a DynamoDB Time-To-Live (TTL) field.
/// The value will be automatically converted to Unix epoch seconds when stored.
/// DynamoDB will automatically delete items when the TTL timestamp is reached.
/// A DateTime and a DateTimeOffset are written alike: the mapper rejects a value before 1970-01-01 and has no upper bound
/// (DynamoDB accepts any Unix seconds Number, so a date after 2038-01-19 is written).
/// Only one property per entity can be marked with this attribute.
/// </summary>
[AttributeUsage(AttributeTargets.Property)]
public class TimeToLiveAttribute : Attribute
{
    // Marker attribute - no properties needed
    // Source generator validates only one per entity
}
