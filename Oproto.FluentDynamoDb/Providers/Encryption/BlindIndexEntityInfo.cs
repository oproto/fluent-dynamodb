using Oproto.FluentDynamoDb.Metadata;

namespace Oproto.FluentDynamoDb.Providers.Encryption;

/// <summary>
/// The attribute names of the blind indexes that an entity type declares, read once from its generated metadata. An entity
/// without a blind index has an empty list and is never touched by the error boundary.
/// </summary>
internal static class BlindIndexEntityInfo<TEntity> where TEntity : IEntityMetadataProvider
{
    internal static readonly string[] IndexAttributeNames = Read();

    private static string[] Read()
    {
        try
        {
            var properties = TEntity.GetEntityMetadata()?.Properties;
            if (properties is null)
            {
                return Array.Empty<string>();
            }

            var names = new List<string>();
            foreach (var property in properties)
            {
                if (property?.BlindIndex is not null && !string.IsNullOrEmpty(property.AttributeName))
                {
                    names.Add(property.AttributeName);
                }
            }
            return names.Count == 0 ? Array.Empty<string>() : names.ToArray();
        }
        catch
        {
            // Metadata that cannot be built is a problem of the entity, not of the error boundary.
            return Array.Empty<string>();
        }
    }
}
