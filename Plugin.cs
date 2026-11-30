using System;
using System.Collections.Generic;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using ServerSync;
using UnityEngine;

namespace BetterStaves;

[BepInPlugin(Guid, Name, Version)]
public sealed class BetterStavesPlugin : BaseUnityPlugin
{
    internal const string Guid = "com.thedefside.betterstaves";
    internal const string Name = "BetterStaves";
    internal const string Version = "1.0.0";
    internal static ConfigEntry<bool> Dundr = null!;
    internal static ConfigEntry<bool> Frost = null!;
    internal static ConfigEntry<bool> Fracturing = null!;
    internal static ConfigEntry<bool> Protection = null!;
    internal static ManualLogSource Log = null!;
    private Harmony? _harmony;
    private ConfigSync _sync = null!;

    private void Awake()
    {
        Log = Logger;
        _sync = new ConfigSync(Guid)
        {
            DisplayName = Name,
            CurrentVersion = Version,
            MinimumRequiredVersion = Version,
            ModRequired = true,
            IsLocked = true
        };
        Dundr = Bind(_sync, "Dundr", "Replace red gemstones with blue gemstones in crafting and upgrades.");
        Frost = Bind(_sync, "Staff of Frost", "Hide the bright frost projectile impact visuals.");
        Fracturing = Bind(_sync, "Staff of Fracturing", "Mute projectile explosion sounds and camera shake.");
        Protection = Bind(_sync, "Staff of Protection", "Replace the distorting shield bubble with a red glow.");
        Dundr.SettingChanged += (_, _) => RecipeChanges.Apply(ObjectDB.instance);
        _harmony = new Harmony(Guid);
        _harmony.PatchAll(typeof(BetterStavesPlugin).Assembly);
        Log.LogInfo("BetterStaves loaded.");
    }

    private ConfigEntry<bool> Bind(ConfigSync sync, string section, string description)
    {
        var entry = Config.Bind(section, "Enabled", true,
            description + " Synchronized by the server.");
        sync.AddConfigEntry(entry).SynchronizedConfig = true;
        return entry;
    }

    private void OnDestroy()
    {
        _harmony?.UnpatchSelf();
    }
}

internal static class RecipeChanges
{
    private static readonly Dictionary<Piece.Requirement, ItemDrop> OriginalResources = new();

    internal static void Apply(ObjectDB? db)
    {
        if (db == null || db.m_recipes == null || db.m_recipes.Count == 0)
            return;

        GameObject bluePrefab = db.GetItemPrefab("GemstoneBlue");
        ItemDrop? blue = bluePrefab != null ? bluePrefab.GetComponent<ItemDrop>() : null;
        if (blue == null)
        {
            BetterStavesPlugin.Log.LogError("Cannot update Dundr: GemstoneBlue was not found in ObjectDB.");
            return;
        }

        bool foundRecipe = false;
        bool foundResource = false;
        foreach (Recipe recipe in db.m_recipes)
        {
            if (recipe == null || recipe.m_item == null || recipe.m_item.gameObject.name != "StaffLightning")
                continue;
            foundRecipe = true;
            foreach (Piece.Requirement requirement in recipe.m_resources)
            {
                if (requirement == null || requirement.m_resItem == null)
                    continue;
                if (!OriginalResources.ContainsKey(requirement) && requirement.m_resItem.gameObject.name == "GemstoneRed")
                    OriginalResources.Add(requirement, requirement.m_resItem);
                if (!OriginalResources.TryGetValue(requirement, out ItemDrop original))
                    continue;
                foundResource = true;
                requirement.m_resItem = BetterStavesPlugin.Dundr.Value ? blue : original;
            }
        }
        if (!foundRecipe || !foundResource)
            BetterStavesPlugin.Log.LogWarning("Dundr recipe or its red gemstone requirement was not found.");
    }
}

[HarmonyPatch(typeof(ObjectDB), "Awake")]
internal static class ObjectDbAwakePatch
{
    private static void Postfix(ObjectDB __instance) => RecipeChanges.Apply(__instance);
}

[HarmonyPatch(typeof(ObjectDB), nameof(ObjectDB.CopyOtherDB))]
internal static class ObjectDbCopyPatch
{
    private static void Postfix(ObjectDB __instance) => RecipeChanges.Apply(__instance);
}

internal static class EffectChanges
{
    internal static bool IsNamed(Component component, params string[] names)
    {
        Transform? current = component.transform;
        while (current != null)
        {
            string name = current.gameObject.name;
            foreach (string expected in names)
            {
                if (name == expected || name == expected + "(Clone)")
                    return true;
            }
            current = current.parent;
        }
        return false;
    }

    internal static bool IsFracturing(Component component) => IsNamed(component,
        "fx_clusterbombstaff_hit", "fx_clusterbombstaff_splinter_hit",
        "sfx_staff_grenade_impact_big", "sfx_staff_grenade_impact_small");

    internal static void Apply(GameObject effect)
    {
        if (effect == null)
            return;
        if (IsNamed(effect.transform, "vfx_StaffShield"))
        {
            if (effect.GetComponent<ShieldPresentation>() == null)
                effect.AddComponent<ShieldPresentation>();
        }
        else if (BetterStavesPlugin.Frost.Value && IsNamed(effect.transform, "fx_iceshard_hit"))
        {
            foreach (Renderer renderer in effect.GetComponentsInChildren<Renderer>(true))
                renderer.enabled = false;
            foreach (Light light in effect.GetComponentsInChildren<Light>(true))
                light.enabled = false;
        }
    }
}

[HarmonyPatch(typeof(EffectList), nameof(EffectList.Create))]
internal static class EffectListCreatePatch
{
    private static void Postfix(GameObject[] __result)
    {
        foreach (GameObject effect in __result)
            EffectChanges.Apply(effect);
    }
}

[HarmonyPatch(typeof(ZNetView), "Awake")]
internal static class NetworkEffectPatch
{
    private static void Postfix(ZNetView __instance) => EffectChanges.Apply(__instance.gameObject);
}

[HarmonyPatch(typeof(CamShaker), "Start")]
internal static class FracturingShakePatch
{
    private static bool Prefix(CamShaker __instance) =>
        !BetterStavesPlugin.Fracturing.Value || !EffectChanges.IsFracturing(__instance);
}

[HarmonyPatch(typeof(ZSFX), "Awake")]
internal static class FracturingSoundPatch
{
    private static void Prefix(ZSFX __instance)
    {
        if (!BetterStavesPlugin.Fracturing.Value || !EffectChanges.IsFracturing(__instance))
            return;
        __instance.m_minVol = 0f;
        __instance.m_maxVol = 0f;
        AudioSource source = __instance.GetComponent<AudioSource>();
        if (source != null)
            source.mute = true;
    }
}

internal sealed class ShieldPresentation : MonoBehaviour
{
    private readonly Dictionary<Renderer, bool> _renderers = new();
    private Light? _glow;
    private bool? _applied;

    private void Update()
    {
        bool enabled = BetterStavesPlugin.Protection.Value;
        if (_applied == enabled)
            return;
        _applied = enabled;
        if (enabled)
        {
            foreach (Renderer renderer in GetComponentsInChildren<Renderer>(true))
            {
                if (!_renderers.ContainsKey(renderer))
                    _renderers.Add(renderer, renderer.enabled);
                renderer.enabled = false;
            }
            if (_glow == null)
            {
                var glowObject = new GameObject("BetterStaves_RedGlow");
                glowObject.transform.SetParent(transform, false);
                _glow = glowObject.AddComponent<Light>();
                _glow.type = LightType.Point;
                _glow.color = new Color(1f, 0.05f, 0.02f);
                _glow.range = 3f;
                _glow.intensity = 1.5f;
                _glow.shadows = LightShadows.None;
            }
            _glow.enabled = true;
        }
        else
        {
            foreach (var pair in _renderers)
                if (pair.Key != null)
                    pair.Key.enabled = pair.Value;
            _renderers.Clear();
            if (_glow != null)
                _glow.enabled = false;
        }
    }
}
