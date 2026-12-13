using Oproto.FluentDynamoDb.Attributes;

// The blind index search tests declare an entity, so the source generator runs in this project
// and reads the schema version. Declaring it keeps the generator from warning (FDDB110).
[assembly: FluentDynamoDbSchemaVersion(1, 0)]
