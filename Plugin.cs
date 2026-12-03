using System;
using System.Collections;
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
    internal const string Version = "1.2.0";
    internal static ConfigEntry<bool> Dundr = null!;
    internal static ConfigEntry<bool> Frost = null!;
    internal static ConfigEntry<bool> Fracturing = null!;
    internal static ConfigEntry<bool> Protection = null!;
    internal static ConfigEntry<bool> Trollstav = null!;
    internal static ConfigEntry<string> ProtectionStyle = null!;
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
        Frost = Bind(_sync, "Staff of Frost", "Hide the frost launch and impact smoke.");
        Fracturing = Bind(_sync, "Staff of Fracturing", "Reduce projectile explosion sounds by 75% and remove camera shake.");
        Protection = Bind(_sync, "Staff of Protection", "Replace the distorting shield bubble with the selected visual.");
        Trollstav = Bind(_sync, "Trollstav", "Limit summoned trolls to one and scale their health; grant Blood Magic experience on a successful summon.");
        ProtectionStyle = Config.Bind("Staff of Protection", "Visual Style", "Glow",
            new ConfigDescription("Choose Glow, Potion, Wisp, or Matte for the shield visual. Synchronized by the server.",
                new AcceptableValueList<string>("Glow", "Potion", "Wisp", "Matte")));
        _sync.AddConfigEntry(ProtectionStyle).SynchronizedConfig = true;
        DeadRaiser.Initialize(Config, _sync, Log);
        Dundr.SettingChanged += (_, _) => RecipeChanges.Apply(ObjectDB.instance);
        _harmony = new Harmony(Guid);
        _harmony.PatchAll(typeof(BetterStavesPlugin).Assembly);
        Log.LogInfo("BetterStaves loaded.");
    }

    private IEnumerator Start() => DeadRaiser.Start();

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
    private static readonly string[] FracturingEffects =
    {
        "fx_clusterbombstaff_hit", "fx_clusterbombstaff_splinter_hit",
        "sfx_staff_grenade_impact_big", "sfx_staff_grenade_impact_small"
    };

    internal static bool IsNamed(Component component, params string[] names)
    {
        Transform? current = component.transform;
        while (current != null)
        {
            string name = current.gameObject.name;
            foreach (string expected in names)
            {
                if (name == expected ||
                    (name.Length == expected.Length + 7 && name.StartsWith(expected, StringComparison.Ordinal) &&
                     name.EndsWith("(Clone)", StringComparison.Ordinal)))
                    return true;
            }
            current = current.parent;
        }
        return false;
    }

    internal static bool IsFracturing(Component component) => IsNamed(component, FracturingEffects);

    internal static Material? FindGlowMaterial()
    {
        ObjectDB db = ObjectDB.instance;
        GameObject? bow = db != null ? db.GetItemPrefab("BowDraugrFang") : null;
        Transform? glow = bow != null ? bow.transform.Find("attach/DraugrFangBow/Particle System") : null;
        ParticleSystemRenderer? renderer = glow != null ? glow.GetComponent<ParticleSystemRenderer>() : null;
        Material? source = renderer != null ? renderer.sharedMaterial : null;
        if (source == null)
            return _glowMaterial;
        if (_glowMaterial == null || _glowSource != source)
        {
            _glowSource = source;
            _glowMaterial = new Material(source) { name = "BetterStaves_Glow" };
            if (_glowMaterial.HasProperty("_SoftParticlesEnabled"))
                _glowMaterial.SetFloat("_SoftParticlesEnabled", 0f);
            _glowMaterial.DisableKeyword("_SOFTPARTICLES_ON");
            if (_glowMaterial.HasProperty("_MainTex"))
                _glowMaterial.SetTexture("_MainTex", GlowTexture());
        }
        return _glowMaterial;
    }

    private static Texture2D? _glowTexture;

    // Texture packs can blank the bow's glow texture, so use a generated radial gradient.
    private static Texture2D GlowTexture()
    {
        if (_glowTexture != null)
            return _glowTexture;
        const int size = 64;
        var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
        {
            name = "BetterStaves_Glow",
            wrapMode = TextureWrapMode.Clamp,
            hideFlags = HideFlags.HideAndDontSave
        };
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float d = Mathf.Clamp01(Vector2.Distance(new Vector2(x, y), new Vector2(size / 2f - 0.5f, size / 2f - 0.5f)) / (size / 2f));
                float a = Mathf.Pow(1f - d, 2f);
                texture.SetPixel(x, y, new Color(1f, 1f, 1f, a));
            }
        texture.Apply();
        _glowTexture = texture;
        return texture;
    }

    private static Material? _glowMaterial;
    private static Material? _glowSource;

    private static bool IsEffectRoot(Component component, params string[] names)
    {
        string name = component.gameObject.name;
        foreach (string expected in names)
            if (name == expected || name == expected + "(Clone)")
                return true;
        return false;
    }

    internal static Character? FindShieldCharacter(GameObject shield)
    {
        ZNetView view = shield.GetComponent<ZNetView>();
        if (view == null || !view.IsValid() || ZNetScene.instance == null)
            return null;
        ZDO zdo = view.GetZDO();
        long userId = zdo.GetLong(ZDOVars.s_ownerZDOUserId, 0);
        uint id = (uint)zdo.GetLong(ZDOVars.s_ownerZDOId, 0);
        if (userId == 0 || id == 0)
            return null;
        GameObject owner = ZNetScene.instance.FindInstance(new ZDOID(userId, id));
        return owner != null ? owner.GetComponent<Character>() : null;
    }

    internal static void Apply(GameObject effect, Transform? parent = null)
    {
        if (effect == null)
            return;
        if (IsEffectRoot(effect.transform, "vfx_StaffShield"))
        {
            ShieldPresentation presentation = effect.GetComponent<ShieldPresentation>();
            if (presentation == null)
                presentation = effect.AddComponent<ShieldPresentation>();
            if (parent != null)
                presentation.SetCharacter(parent.GetComponentInParent<Character>());
        }
        else if (BetterStavesPlugin.Frost.Value &&
                 IsEffectRoot(effect.transform, "fx_iceshard_launch", "fx_iceshard_hit"))
        {
            Transform smoke = effect.transform.Find("smoke");
            if (smoke != null)
                foreach (ParticleSystemRenderer renderer in smoke.GetComponentsInChildren<ParticleSystemRenderer>(true))
                    renderer.enabled = false;
        }
    }
}

[HarmonyPatch(typeof(EffectList), nameof(EffectList.Create))]
internal static class EffectListCreatePatch
{
    private static void Postfix(GameObject[] __result, Transform baseParent)
    {
        foreach (GameObject effect in __result)
            EffectChanges.Apply(effect, baseParent);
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

internal static class FracturingSound
{
    internal static void ReduceVolume(ZSFX sound)
    {
        if (!BetterStavesPlugin.Fracturing.Value || !EffectChanges.IsFracturing(sound))
            return;
        AudioSource source = sound.GetComponent<AudioSource>();
        if (source != null && source.isPlaying)
            source.volume *= 0.25f;
    }
}

[HarmonyPatch(typeof(ZSFX), nameof(ZSFX.Play))]
internal static class FracturingSoundPlayPatch
{
    private static void Postfix(ZSFX __instance) => FracturingSound.ReduceVolume(__instance);
}

[HarmonyPatch(typeof(ZSFX), nameof(ZSFX.CustomUpdate))]
internal static class FracturingSoundUpdatePatch
{
    private static void Postfix(ZSFX __instance) => FracturingSound.ReduceVolume(__instance);
}

internal sealed class ShieldPresentation : MonoBehaviour
{
    private readonly Dictionary<Renderer, bool> _renderers = new();
    private readonly List<GameObject> _visuals = new();
    private Character? _character;
    private BodyGlow? _bodyGlow;
    private WispOrbit? _wisp;
    private Renderer? _matteRenderer;
    private Material[]? _originalMaterials;
    private Material? _matteMaterial;
    private bool _active;
    private string? _selectedStyle;
    private bool _warningLogged;
    private float _nextAttempt;
    private float _warningTime;

    private void Awake() => _warningTime = Time.time + 10f;

    internal void SetCharacter(Character? character)
    {
        if (character == null)
            return;
        _character = character;
        if (_bodyGlow != null)
            _bodyGlow.SetCharacter(character);
        if (_wisp != null)
            _wisp.SetCharacter(character);
    }

    private void Update()
    {
        if (!BetterStavesPlugin.Protection.Value)
        {
            if (_active)
                RestoreShield();
            _warningTime = Time.time + 10f;
            _warningLogged = false;
            _selectedStyle = null;
            return;
        }

        string style = BetterStavesPlugin.ProtectionStyle.Value;
        if (_selectedStyle != style)
        {
            if (_active)
                RestoreShield();
            _selectedStyle = style;
            _warningLogged = false;
            _warningTime = Time.time + 10f;
            _nextAttempt = 0f;
        }
        if (style != "Glow" && style != "Potion" && style != "Wisp" && style != "Matte")
        {
            if (!_warningLogged)
            {
                BetterStavesPlugin.Log.LogError($"Unknown Protection visual style '{style}'; retaining the original shield.");
                _warningLogged = true;
            }
            return;
        }
        if (_active)
        {
            if (_bodyGlow != null || _wisp != null)
            {
                bool ready = _bodyGlow != null ? _bodyGlow.HasAuras : _wisp != null && _wisp.Ready;
                foreach (var pair in _renderers)
                    if (pair.Key != null)
                        pair.Key.enabled = !ready && pair.Value;
            }
            return;
        }
        if (Time.time < _nextAttempt)
            return;
        _nextAttempt = Time.time + 1f;

        GameObject? potionEffect = null;
        if (style == "Potion")
        {
            potionEffect = FindPotionEffect();
            if (potionEffect == null || !HasActiveParticles(potionEffect))
            {
                if (!_warningLogged && Time.time >= _warningTime)
                {
                    BetterStavesPlugin.Log.LogWarning("Cannot find the medium healing potion visual; retaining the original shield.");
                    _warningLogged = true;
                }
                return;
            }
        }

        Renderer[] shieldRenderers = GetComponentsInChildren<Renderer>(true);
        if (style == "Glow")
        {
            var glow = new GameObject("BetterStaves_BodyGlow");
            glow.transform.SetParent(transform, false);
            _bodyGlow = glow.AddComponent<BodyGlow>();
            if (!_bodyGlow.Initialize(gameObject, _character))
            {
                Destroy(glow);
                _bodyGlow = null;
                if (!_warningLogged && Time.time >= _warningTime)
                {
                    BetterStavesPlugin.Log.LogWarning("Cannot find the Draugr Fang glow material; retaining the original shield.");
                    _warningLogged = true;
                }
                return;
            }
            _visuals.Add(glow);
        }
        else if (style == "Wisp")
        {
            var wisp = new GameObject("BetterStaves_Wisp");
            wisp.transform.SetParent(transform, false);
            _wisp = wisp.AddComponent<WispOrbit>();
            if (!_wisp.Initialize(gameObject, _character))
            {
                Destroy(wisp);
                _wisp = null;
                if (!_warningLogged && Time.time >= _warningTime)
                {
                    BetterStavesPlugin.Log.LogWarning("Cannot find the wisp glow material; retaining the original shield.");
                    _warningLogged = true;
                }
                return;
            }
            _visuals.Add(wisp);
        }
        else if (style == "Matte" && !CreateMatteBubble())
        {
            if (!_warningLogged && Time.time >= _warningTime)
            {
                BetterStavesPlugin.Log.LogWarning("Cannot create the matte bubble; retaining the original shield.");
                _warningLogged = true;
            }
            return;
        }
        if (potionEffect != null)
        {
            foreach (Transform child in potionEffect.transform)
            {
                if (!IsPotionParticle(child))
                    continue;

                GameObject visual = Instantiate(child.gameObject, transform, false);
                _visuals.Add(visual);
                foreach (ParticleSystem particles in visual.GetComponentsInChildren<ParticleSystem>(true))
                {
                    particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                    var main = particles.main;
                    main.loop = true;
                    particles.Play(true);
                }
            }
        }
        foreach (Renderer renderer in shieldRenderers)
        {
            _renderers.Add(renderer, renderer.enabled);
            if (_bodyGlow == null && _wisp == null)
                renderer.enabled = renderer == _matteRenderer && renderer.enabled;
        }
        _active = true;
    }

    private bool CreateMatteBubble()
    {
        Transform sphere = transform.Find("Sphere");
        Renderer? renderer = sphere != null ? sphere.GetComponent<Renderer>() : null;
        Material? source = EffectChanges.FindGlowMaterial();
        if (renderer == null || source == null || !source.HasProperty("_MainTex") || !source.HasProperty("_Color"))
            return false;

        _matteRenderer = renderer;
        _originalMaterials = renderer.sharedMaterials;
        _matteMaterial = new Material(source) { name = "BetterStaves_MatteBubble" };
        _matteMaterial.SetTexture("_MainTex", Texture2D.whiteTexture);
        _matteMaterial.SetColor("_Color", new Color(1f, 0.08f, 0.08f, 0.14f));
        _matteMaterial.SetFloat("_SoftParticlesEnabled", 0f);
        _matteMaterial.DisableKeyword("_SOFTPARTICLES_ON");
        renderer.sharedMaterial = _matteMaterial;
        return true;
    }

    private static GameObject? FindPotionEffect()
    {
        ObjectDB db = ObjectDB.instance;
        if (db == null)
            return null;
        GameObject potion = db.GetItemPrefab("MeadHealthMedium");
        ItemDrop? item = potion != null ? potion.GetComponent<ItemDrop>() : null;
        StatusEffect? status = item?.m_itemData?.m_shared?.m_consumeStatusEffect;
        if (status == null || status.m_startEffects?.m_effectPrefabs == null)
            return null;
        foreach (EffectList.EffectData effect in status.m_startEffects.m_effectPrefabs)
            if (effect.m_enabled && effect.m_prefab != null && effect.m_prefab.name == "vfx_Potion_health_medium")
                return effect.m_prefab;
        return null;
    }

    private static bool HasActiveParticles(GameObject effect)
    {
        foreach (Transform child in effect.transform)
            if (IsPotionParticle(child))
                return true;
        return false;
    }

    private static bool IsPotionParticle(Transform child) =>
        child.gameObject.activeSelf && child.name != "flare" && child.GetComponent<ParticleSystem>() != null;

    private void RestoreShield()
    {
        if (_matteRenderer != null && _originalMaterials != null)
            _matteRenderer.sharedMaterials = _originalMaterials;
        if (_matteMaterial != null)
            Destroy(_matteMaterial);
        _matteRenderer = null;
        _originalMaterials = null;
        _matteMaterial = null;
        foreach (var pair in _renderers)
            if (pair.Key != null)
                pair.Key.enabled = pair.Value;
        _renderers.Clear();
        foreach (GameObject visual in _visuals)
        {
            if (visual == null)
                continue;
            visual.SetActive(false);
            Destroy(visual);
        }
        _visuals.Clear();
        _bodyGlow = null;
        _wisp = null;
        _active = false;
    }

    private void OnDestroy()
    {
        if (_matteMaterial != null)
            Destroy(_matteMaterial);
    }
}
