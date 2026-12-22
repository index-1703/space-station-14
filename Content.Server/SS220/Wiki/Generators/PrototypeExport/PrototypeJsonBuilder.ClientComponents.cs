// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using System.Collections.Frozen;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Text.Json.Nodes;
using Content.Server.SS220.Wiki.Generators.PrototypeExport.Serialization;
using Content.Shared.FixedPoint;
using Robust.Shared.Audio;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.Markdown;
using Robust.Shared.Serialization.Markdown.Mapping;
using Robust.Shared.Serialization.Markdown.Sequence;
using Robust.Shared.Serialization.Markdown.Value;

namespace Content.Server.SS220.Wiki.Generators.PrototypeExport;

internal sealed partial class PrototypeJsonBuilder
{
    // Fields defined only by the client on components that also exist on the server.
    private static readonly FrozenDictionary<string, string[]> KnownClientFields = new Dictionary<string, string[]>
    {
        ["LightBehaviour"] = ["behaviours"],
        ["TextureFadeOverlay"] = ["layers", "isEnabled", "deleteAfterFadedOut"],
        ["WristWatch"] = ["style"],
        ["Instrument"] = ["handheld"],
        ["PointingArrow"] = ["offset"],
        ["ExpendableLight"] = ["glowColorLit", "iconStateSpent", "iconStateLit", "spriteShaderLit", "spriteShaderSpent"],
    }.ToFrozenDictionary(StringComparer.Ordinal);

    /// <summary>
    /// ComponentRegistrySerializer skips ignored components when composing parent registries.
    /// Ask the engine for the full lineage, including abstract prototypes, and fill missing
    /// mapping keys using its untyped composition. Never replace a loaded server component.
    /// </summary>
    private Dictionary<string, MappingDataNode> GetClientComponentMappings(EntityPrototype entity)
    {
        var mappings = new Dictionary<string, MappingDataNode>(StringComparer.Ordinal);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (id, _) in prototypes.EnumerateAllParents<EntityPrototype>(entity.ID, includeSelf: true))
        {
            if (!seen.Add(id) || !prototypes.TryGetMapping(typeof(EntityPrototype), id, out var source) ||
                !source.TryGet<SequenceDataNode>("components", out var sequence))
                continue;

            foreach (var component in sequence.Sequence.Cast<MappingDataNode>())
            {
                var name = component.Get<ValueDataNode>("type").Value;
                if (entity.Components.ContainsKey(name) && !KnownClientFields.ContainsKey(name))
                    continue;

                if (!mappings.TryAdd(name, component) && !ReferenceEquals(mappings[name], component))
                    mappings[name] = manager.CombineMappings(mappings[name], component);
            }
        }

        return mappings;
    }

    private void MergeClientComponentData(EntityPrototype entity, JsonObject components, string path)
    {
        foreach (var (name, mapping) in GetClientComponentMappings(entity))
        {
            var server = components[name] as JsonObject;
            var result = server ?? new JsonObject();
            foreach (var (key, node) in mapping.Children.OrderBy(pair => pair.Key, StringComparer.Ordinal))
            {
                if (key == "type" || result.ContainsKey(key))
                    continue;

                // A server component can share a name with a richer client implementation.
                // Only add confirmed client fields; never restore excluded or obsolete YAML keys.
                if (server != null && (!KnownClientFields.TryGetValue(name, out var fields) || !fields.Contains(key)))
                    continue;

                var fieldPath = $"{path}.components.{name}.{key}";
                result.Add(key, BuildClientField(name, key, node, fieldPath));
            }

            if (server == null)
                components.Add(name, result);
        }

        var sorted = components.OrderBy(pair => pair.Key, StringComparer.Ordinal).ToArray();
        components.Clear();
        foreach (var (name, component) in sorted)
        {
            components.Add(name, component);
        }
    }

    private JsonNode? BuildClientField(string component, string key, DataNode node, string path, bool nested = false)
    {
        if (!nested && node is SequenceDataNode sequence &&
            (component, key) is ("LightBehaviour", "behaviours") or ("TextureFadeOverlay", "layers"))
            return BuildClientSequence(component, sequence, path);

        var type = GetKnownClientFieldType(component, key);
        if (type != null && !node.IsNull)
        {
            try
            {
                var result = _nodeBuilder.Build(manager.Read(type, node, skipHook: true), type, path);
                if (component == "Sprite" && node is SequenceDataNode layers && result is JsonArray serialized)
                    PreserveUnknownSpriteLayerFields(layers, serialized, path);

                return result;
            }
            catch (Exception e)
            {
                context.ReportWarning("Client field read failed; using source mapping", type, e, path);
            }
        }

        return _nodeBuilder.Build(node, typeof(DataNode), path);
    }

    private JsonArray BuildClientSequence(string component, SequenceDataNode sequence, string path)
    {
        var result = new JsonArray();
        foreach (var item in sequence.Sequence)
        {
            var itemPath = $"{path}[{result.Count}]";
            if (item is not MappingDataNode mapping)
            {
                result.Add(_nodeBuilder.Build(item, typeof(DataNode), itemPath));
                continue;
            }

            var fields = new JsonObject();
            foreach (var (key, child) in mapping.Children.OrderBy(pair => pair.Key, StringComparer.Ordinal))
            {
                fields.Add(key, BuildClientField(component, key, child, itemPath + "." + key, nested: true));
            }

            result.Add(item.Tag?.StartsWith(JsonNodeBuilder.TypeTagPrefix, StringComparison.Ordinal) == true
                ? new JsonObject { [item.Tag] = fields }
                : fields);
        }

        return result;
    }

    private void PreserveUnknownSpriteLayerFields(SequenceDataNode layers, JsonArray serialized, string path)
    {
        for (var i = 0; i < layers.Count; i++)
        {
            if (layers[i] is not MappingDataNode source || serialized[i] is not JsonObject layer)
                continue;

            foreach (var (name, value) in source.Children.OrderBy(pair => pair.Key, StringComparer.Ordinal))
            {
                if (layer.ContainsKey(name))
                    continue;

                var fieldPath = $"{path}[{i}].{name}";
                context.ReportWarning($"Unknown sprite layer field '{name}'; kept as supplied", typeof(PrototypeLayerData), suffix: fieldPath);
                layer.Add(name, _nodeBuilder.Build(value, typeof(DataNode), fieldPath));
            }
        }
    }

    /// <summary>
    /// Only the client has the component definitions. Supply known shared field types where
    /// plain YAML scalars would lose their type. Keep layer keys and enum references verbatim.
    /// </summary>
    private static Type? GetKnownClientFieldType(string component, string key)
    {
        return (component, key) switch
        {
            ("Sprite", "layers") => typeof(List<PrototypeLayerData>),
            ("LightBehaviour", "colors") => typeof(List<Color>),
            ("LightBehaviour", "startValue" or "endValue" or "minDuration" or "maxDuration") or
                ("TextureFadeOverlay", "fadeProgress" or "minProgress" or "maxProgress" or "pulseMagnitude" or "pulseRate" or "progressSpeed") => typeof(float),
            ("LightBehaviour", "isLooped" or "enabled" or "reverseWhenFinished") or ("Instrument", "handheld") or
                ("TextureFadeOverlay", "isEnabled" or "deleteAfterFadedOut") => typeof(bool),
            ("TextureFadeOverlay", "zIndex") => typeof(int),
            ("TextureFadeOverlay", "modulate") or ("ExpendableLight", "glowColorLit") => typeof(Color),
            ("PointingArrow", "offset") => typeof(Vector2),
            ("GenericVisualizer", "visuals") => typeof(Dictionary<string, Dictionary<string, Dictionary<string, PrototypeLayerData>>>),
            ("ToggleableVisuals" or "GunByHasAmmoVisuals", "inhandVisuals" or "clothingVisuals") => typeof(Dictionary<string, List<PrototypeLayerData>>),
            ("TimerTriggerVisuals", "primingSound") or ("PoweredLightVisuals", "blinkingSound") => typeof(SoundSpecifier),
            ("DamageVisuals", "thresholds") => typeof(List<FixedPoint2>),
            ("Clickable", "bounds") => typeof(Dictionary<string, Box2>),
            ("Sprite", "rotation") => typeof(Angle),
            ("Sprite", "offset" or "scale") or ("TextScreenVisuals", "textOffset" or "timerOffset") or
                ("PaperVisuals", "maxWritableArea" or "backgroundScale") => typeof(Vector2),
            ("PaperVisuals", "backgroundPatchMargin" or "contentMargin" or "headerMargin" or "footerMargin") => typeof(Box2),
            ("Sprite" or "TextScreenVisuals", "color") or ("FireVisuals", "lightColor") or
                ("PaperVisuals", "backgroundModulate" or "contentImageModulate" or "fontAccentColor") => typeof(Color),
            (_, "netsync") or ("Sprite", "visible" or "granularLayersRendering" or "overrideContainerOcclusion" or
                "getScreenTexture" or "raiseShaderEvent" or "loop" or "snapCardinals" or "noRot" or "enableOverrideDir") or
                ("MagazineVisuals", "zeroVisible") or ("DamageVisuals", "trackAllDamage" or "overlay") or
                ("GuideHelp", "openOnActivation" or "includeChildren") or ("SpentAmmoVisuals", "suffix") or
                ("PaperVisuals", "backgroundImageTile") or ("WeaponArcVisuals", "fadeOut") => typeof(bool),
            ("MagazineVisuals", "steps") or ("ForcefieldGeneratorVisuals", "powerSteps") or ("TextScreenVisuals", "rows") or
                ("EntityStorageVisuals", "closedDrawDepth" or "openDrawDepth") or ("StorageContainerVisuals", "maxFillLevels") or
                ("PaperVisuals", "contentImageNumLines") => typeof(int),
            ("DamageVisuals", "damageDivisor") or ("FoamVisuals" or "VaporVisuals", "animationTime") or
                ("PotencyVisuals", "minimumScale" or "maximumScale") or ("LightFade", "duration") or
                ("FireVisuals", "lightEnergyPerStack" or "lightRadiusPerStack" or "maxLightEnergy" or "maxLightRadius") => typeof(float),
            _ => null,
        };
    }
}
