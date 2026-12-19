using System.Text;
using Oproto.FluentDynamoDb.SourceGenerator.Models;

namespace Oproto.FluentDynamoDb.SourceGenerator.Generators;

/// <summary>
/// Emits the code of a bound <c>[BlindIndex]</c>: the hash step of the generated <c>ToDynamoDbAsync</c>, the read-back of the
/// index property, the <c>IBlindIndexSource</c> method and the metadata. Only a valid declaration is emitted. A declaration with
/// an error keeps the code that the entity had before the attribute existed (the property is mapped as a plain string).
/// </summary>
internal static class BlindIndexEmitter
{
    /// <summary>The interface that an entity or a projection with a bound blind index gets.</summary>
    internal const string SourceInterface = "IBlindIndexSource";

    /// <summary>Returns the index properties of an entity that are emitted (valid declarations), in declaration order.</summary>
    internal static IReadOnlyList<PropertyModel> EmittedIndexes(EntityModel entity)
        => entity.Properties.Where(p => p.IsEmittedBlindIndex && p.HasAttributeMapping).ToArray();

    /// <summary>
    /// Emits the hash of every bound index, in declaration order. It runs after the property loop, so the source has been
    /// encrypted first (and the missing-encryptor error comes first). A <c>null</c> or empty source writes no attribute.
    /// </summary>
    internal static void EmitWrites(StringBuilder sb, EntityModel entity)
    {
        var indexes = EmittedIndexes(entity);
        var counter = 0;
        foreach (var property in indexes)
        {
            var index = property.BlindIndex!;
            var variable = $"blindIndex{counter++}";
            var label = MapperGenerator.EscapeString(index.Label);
            var provider = index.ProviderName == null ? "null" : $"\"{MapperGenerator.EscapeString(index.ProviderName)}\"";
            var source = PropertyMappingEmitter.EscapePropertyName(index.SourcePropertyName!);

            sb.AppendLine();
            sb.AppendLine($"                // Blind index {label} (source {index.SourcePropertyName}): written after the source is encrypted, no attribute for a null or empty source");
            sb.AppendLine($"                var {variable} = await BlindIndexWriteSupport.ComputeStoredValueAsync(");
            sb.AppendLine($"                    options, \"{label}\", {provider}, {index.KeyVersion}, BlindIndexNormalization.{index.Normalization}, {index.Bits},");
            sb.AppendLine($"                    typedEntity.{source}, cancellationToken).ConfigureAwait(false);");
            sb.AppendLine($"                if ({variable} != null)");
            sb.AppendLine("                {");
            sb.AppendLine($"                    item[\"{label}\"] = new AttributeValue {{ S = {variable} }};");
            sb.AppendLine("                }");
        }
    }

    /// <summary>The index property reads back <c>null</c>: the hash is not the value.</summary>
    internal static void EmitReadNull(StringBuilder sb, PropertyModel property, string indentation)
    {
        var name = PropertyMappingEmitter.EscapePropertyName(property.PropertyName);
        var value = property.IsNullable ? "null" : "null!";
        sb.AppendLine($"{indentation}// {property.PropertyName} is a blind index: it is written from its source and reads back null");
        sb.AppendLine($"{indentation}entity.{name} = {value};");
    }

    /// <summary>
    /// Emits the <c>GetBlindIndexSourceText</c> method for the bound indexes of the given source properties.
    /// </summary>
    /// <param name="sb">The builder.</param>
    /// <param name="sourceProperties">The properties that are the source of at least one bound index.</param>
    internal static void EmitSourceTextMethod(StringBuilder sb, IEnumerable<PropertyModel> sourceProperties)
    {
        sb.AppendLine();
        sb.AppendLine("        /// <inheritdoc />");
        sb.AppendLine("        public string? GetBlindIndexSourceText(string indexAttributeName)");
        sb.AppendLine("        {");
        sb.AppendLine("            switch (indexAttributeName)");
        sb.AppendLine("            {");
        foreach (var source in sourceProperties)
        {
            foreach (var index in source.BoundBlindIndexes)
            {
                sb.AppendLine($"                case \"{MapperGenerator.EscapeString(index.Label)}\":");
            }
            sb.AppendLine($"                    return this.{PropertyMappingEmitter.EscapePropertyName(source.PropertyName)};");
        }
        sb.AppendLine("                default:");
        sb.AppendLine("                    throw new ArgumentException(\"The type has no blind index with this attribute name.\", nameof(indexAttributeName));");
        sb.AppendLine("            }");
        sb.AppendLine("        }");
    }

    /// <summary>Emits <c>BlindIndex</c> and <c>BoundBlindIndexes</c> of a property's metadata.</summary>
    /// <param name="md">The qualifier of the metadata namespace (empty in an entity file).</param>
    /// <param name="op">The qualifier of the attributes namespace (empty in an entity file).</param>
    internal static void EmitMetadata(StringBuilder sb, PropertyModel property, string md, string op)
    {
        if (property.IsEmittedBlindIndex)
        {
            sb.AppendLine("                        BlindIndex =");
            EmitMetadataValue(sb, property.BlindIndex!, md, op, "                            ");
        }

        if (property.BoundBlindIndexes.Length > 0)
        {
            sb.AppendLine($"                        BoundBlindIndexes = new {md}BlindIndexMetadata[]");
            sb.AppendLine("                        {");
            foreach (var index in property.BoundBlindIndexes)
            {
                EmitMetadataValue(sb, index, md, op, "                            ");
            }
            sb.AppendLine("                        },");
        }
    }

    private static void EmitMetadataValue(StringBuilder sb, BlindIndexModel index, string md, string op, string indent)
    {
        var provider = index.ProviderName == null ? "null" : $"\"{MapperGenerator.EscapeString(index.ProviderName)}\"";
        sb.AppendLine($"{indent}new {md}BlindIndexMetadata");
        sb.AppendLine($"{indent}{{");
        sb.AppendLine($"{indent}    Label = \"{MapperGenerator.EscapeString(index.Label)}\",");
        sb.AppendLine($"{indent}    SourcePropertyName = {(index.SourcePropertyName == null ? "null" : $"\"{MapperGenerator.EscapeString(index.SourcePropertyName)}\"")},");
        sb.AppendLine($"{indent}    KeyVersion = {index.KeyVersion},");
        sb.AppendLine($"{indent}    ProviderName = {provider},");
        sb.AppendLine($"{indent}    Normalization = {op}BlindIndexNormalization.{index.Normalization},");
        sb.AppendLine($"{indent}    Bits = {index.Bits},");
        sb.AppendLine($"{indent}}},");
    }
}
