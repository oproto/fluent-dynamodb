using Oproto.FluentDynamoDb.SourceGenerator.Generators;
using Oproto.FluentDynamoDb.SourceGenerator.Models;
namespace Oproto.FluentDynamoDb.SourceGenerator.Analysis;
/// <summary>
/// Fills <see cref="RelationshipModel.ChildSensitiveKeyAttributeNames"/>: for every <c>[RelatedEntity]</c> relationship, the
/// partition key and sort key attributes that the child entity or one of its descendants declares as <c>[Sensitive]</c> or
/// <c>[Encrypted]</c>. The mapper of the parent reads the items of its children with the sort key attribute of the table, so
/// it must treat that attribute as sensitive when a child does, although the parent's own sort key is not (issue #349). Runs
/// after <see cref="PatternResolutionPass"/> has set the entity type of every relationship, and before code generation.
/// </summary>
internal static class RelatedKeySensitivityPass
{
    /// <summary>
    /// Sets <see cref="RelationshipModel.ChildSensitiveKeyAttributeNames"/> on every relationship of every entity.
    /// A child that is not an entity of the same table gets an empty array: such a relationship generates no code.
    /// </summary>
    /// <param name="entitiesByTable">All entities grouped by table name.</param>
    public static void Resolve(Dictionary<string, List<EntityModel>> entitiesByTable)
    {
        foreach (var tableGroup in entitiesByTable)
        {
            foreach (var entity in tableGroup.Value)
            {
                foreach (var relationship in entity.Relationships)
                {
                    relationship.ChildSensitiveKeyAttributeNames = HiddenKeysBelow(relationship, tableGroup.Value, new HashSet<EntityModel>());
                }
            }
        }
    }
    // The hidden key attributes of the child of the relationship, and of every entity below the child.
    private static string[] HiddenKeysBelow(RelationshipModel relationship, List<EntityModel> table, HashSet<EntityModel> visiting)
    {
        var childName = PatternResolutionPass.ResolveChildTypeName(relationship);
        var child = string.IsNullOrEmpty(childName) ? null : PatternResolutionPass.FindEntityByClassName(table, childName!);
        if (child == null || !visiting.Add(child))
        {
            return Array.Empty<string>();
        }
        var hidden = new HashSet<string>(StringComparer.Ordinal);
        foreach (var key in child.Properties.Where(p => p.HasAttributeMapping && (p.IsPartitionKey || p.IsSortKey)))
        {
            if (PropertyMappingEmitter.HidesKeyText(child, key))
            {
                hidden.Add(key.AttributeName);
            }
        }
        foreach (var grandchild in child.Relationships)
        {
            hidden.UnionWith(HiddenKeysBelow(grandchild, table, visiting));
        }
        visiting.Remove(child);
        return hidden.ToArray();
    }
}
