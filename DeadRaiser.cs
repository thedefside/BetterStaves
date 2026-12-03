using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using ServerSync;
using UnityEngine;
using Object = UnityEngine.Object;

namespace BetterStaves;

internal static class DeadRaiser
{
    private const string Section = "Dead Raiser";
    internal static readonly string SummonPrefabName = "SummonNPC_Summon";
    private static readonly string[] ExcludedPrefabPrefixes =
        { "FW", "SP", "Goblin", "Charred", "Dverger", "Jotun", "StoneGolem" };
    private static readonly string[] SummonShieldPrefabs = { "ShieldWood", "ShieldBronzeBuckler" };
    internal static ManualLogSource LogSource { get; private set; } = null!;
    internal static ConfigEntry<bool> EnableMod { get; private set; } = null!;
    internal static ConfigEntry<bool> DebugLogging { get; private set; } = null!;
    internal static ConfigEntry<string> NpcNames { get; private set; } = null!;
    internal static ConfigEntry<string> BodyType { get; private set; } = null!;
    internal static ConfigEntry<string> HairPrefab { get; private set; } = null!;
    internal static ConfigEntry<string> BeardPrefab { get; private set; } = null!;
    internal static ConfigEntry<string> HairColor { get; private set; } = null!;
    internal static ConfigEntry<string> SkinColor { get; private set; } = null!;
    internal static ConfigEntry<string> HelmetPrefab { get; private set; } = null!;
    internal static ConfigEntry<string> ChestPrefab { get; private set; } = null!;
    internal static ConfigEntry<string> LegsPrefab { get; private set; } = null!;
    internal static ConfigEntry<string> CapePrefab { get; private set; } = null!;
    internal static ConfigEntry<string> MeleeWeapon { get; private set; } = null!;
    internal static ConfigEntry<string> BowPrefab { get; private set; } = null!;
    internal static readonly Dictionary<string, ConfigEntry<string>> ShieldAppearances = new(StringComparer.Ordinal);

    private static ConfigFile PluginConfig { get; set; } = null!;
    private static ConfigFile? LegacyConfig { get; set; }
    internal static ConfigSync ServerConfigSync { get; private set; } = null!;
    private static bool _appearanceConfigBound;
    internal static bool AppearanceConfigBound => _appearanceConfigBound;
    internal static bool UsesSkeletonBody =>
        string.Equals(BodyType.Value, "Skeleton", StringComparison.OrdinalIgnoreCase);

    internal static void Initialize(ConfigFile config, ConfigSync sync, ManualLogSource log)
    {
        LogSource = log;
        PluginConfig = config;
        ServerConfigSync = sync;
        string legacyPath = Path.Combine(Paths.ConfigPath, "com.summonnpc.valheim.cfg");
        if (File.Exists(legacyPath))
            LegacyConfig = new ConfigFile(legacyPath, false) { SaveOnConfigSet = false };
        EnableMod = config.Bind(Section, "Enabled", LegacyValue("General", "Enable Mod", true),
            "Set to false to leave the game's summon behavior unchanged. Restart the game after changing this setting.");
        DebugLogging = config.Bind(Section, "Debug Logging", LegacyValue("General", "Debug Logging", false),
            "Enable extra local troubleshooting messages. Restart to capture startup details.");
        string legacyNames = LegacyValue("Summon", "NPC Names", "Default");
        NpcNames = config.Bind(Section, "NPC Names",
            legacyNames == "NPC" ? "Default" : legacyNames, // "NPC" was the old default, not a deliberate choice.
            "Comma-separated names; one name is randomly selected for each summon. " +
            "Leave blank or use Default to keep the game's random summon names.");
        BodyType = config.Bind(Section, "Body Type", LegacyValue("Appearance", "Body Type", "Male"),
            new ConfigDescription(
                "Body model used by the summoned NPC: Male, Female, or the vanilla skeleton. " +
                "Restart the game after changing this setting. Hair and beard appearance settings apply to player bodies.",
                new AcceptableValueList<string>("Male", "Female", "Skeleton")));
        AddSynchronizedConfigEntry(EnableMod);
        AddSynchronizedConfigEntry(NpcNames);
        AddSynchronizedConfigEntry(BodyType);

        HairPrefab = BindPrefabChoice("Hair", "HairNone", "Hair prefab name; use HairNone to remove hair.");
        BeardPrefab = BindPrefabChoice("Beard", "BeardNone", "Beard prefab name; use BeardNone to remove the beard.");
        HairColor = config.Bind(Section, "Hair Color", LegacyValue("Appearance", "Hair Color", "#8C6345"),
            "Hex hair color, such as #8C6345. Use Default to preserve the game's default hair color.");
        SkinColor = config.Bind(Section, "Skin Color", LegacyValue("Appearance", "Skin Color", "#A6A6A6"),
            "Hex skin color, such as #A6A6A6.");
        AddSynchronizedConfigEntry(HairColor);
        AddSynchronizedConfigEntry(SkinColor);
        HelmetPrefab = BindPrefabChoice("Helmet Prefab", "HelmetBronze",
            "Helmet prefab name, or None to remove the helmet.", "Equipment");
        ChestPrefab = BindPrefabChoice("Chest Prefab", "ArmorBronzeChest",
            "Chest armor prefab name, or None to remove chest armor.", "Equipment");
        LegsPrefab = BindPrefabChoice("Legs Prefab", "ArmorBronzeLegs",
            "Leg armor prefab name, or None to remove leg armor.", "Equipment");
        CapePrefab = BindPrefabChoice("Cape Prefab", "CapeTrollHide",
            "Cape prefab name, or None to remove the cape.", "Equipment");
        MeleeWeapon = BindPrefabChoice("Melee Weapon", "Default",
            "Weapon appearance. Default keeps the vanilla look; " +
            "combat and ranged loadouts remain unchanged.", "Equipment");
        BowPrefab = BindPrefabChoice("Bow Prefab", "Default",
            "Bow appearance for ranged summons. Default keeps the vanilla look; " +
            "damage, attacks, and summon loadout chances remain unchanged.", "Equipment");
        BindShieldAppearances();
    }

    private static T LegacyValue<T>(string section, string key, T defaultValue) =>
        LegacyConfig != null ? LegacyConfig.Bind(section, key, defaultValue).Value : defaultValue;

    internal static IEnumerator Start()
    {
        while (!IsObjectDatabaseReady(ObjectDB.instance))
        {
            yield return null;
        }

        BindAppearanceConfig(ObjectDB.instance);

        while (ZNet.instance == null ||
               ZNetScene.instance == null ||
               !ServerConfigSync.InitialSyncDone)
        {
            yield return null;
        }

        RegisterSummonNpcPatch.TryRegister(ZNetScene.instance);
    }

    internal static void TryBindAppearanceConfig()
    {
        ObjectDB? objectDatabase = ObjectDB.instance;
        if (IsObjectDatabaseReady(objectDatabase))
        {
            BindAppearanceConfig(objectDatabase);
        }
    }

    private static bool IsObjectDatabaseReady(ObjectDB? objectDatabase)
    {
        return objectDatabase != null &&
               objectDatabase.m_items.Count > 0;
    }

    private static void BindAppearanceConfig(ObjectDB objectDatabase)
    {
        if (_appearanceConfigBound)
        {
            return;
        }

        string[] hairOptions = GetPrefabOptions(objectDatabase, PrefabChoice.Hair, "HairNone");
        string[] beardOptions = GetPrefabOptions(objectDatabase, PrefabChoice.Beard, "BeardNone");
        string[] helmetOptions = GetPrefabOptions(objectDatabase, PrefabChoice.Helmet, "HelmetBronze");
        string[] chestOptions = GetPrefabOptions(objectDatabase, PrefabChoice.Chest, "ArmorBronzeChest");
        string[] legsOptions = GetPrefabOptions(objectDatabase, PrefabChoice.Legs, "ArmorBronzeLegs");
        string[] capeOptions = GetPrefabOptions(objectDatabase, PrefabChoice.Cape, "CapeTrollHide");
        string[] meleeWeaponOptions = GetMeleeWeaponOptions(objectDatabase);
        string[] bowOptions = GetBowOptions(objectDatabase);
        string[] shieldOptions = GetPrefabOptions(objectDatabase, PrefabChoice.Shield, "None");
        shieldOptions[0] = "Default";

        SetPrefabOptions(HairPrefab, hairOptions);
        SetPrefabOptions(BeardPrefab, beardOptions);
        SetPrefabOptions(HelmetPrefab, helmetOptions);
        SetPrefabOptions(ChestPrefab, chestOptions);
        SetPrefabOptions(LegsPrefab, legsOptions);
        SetPrefabOptions(CapePrefab, capeOptions);
        SetPrefabOptions(MeleeWeapon, meleeWeaponOptions);
        SetPrefabOptions(BowPrefab, bowOptions);
        foreach (ConfigEntry<string> shield in ShieldAppearances.Values)
            SetPrefabOptions(shield, shieldOptions);

        if (shieldOptions.Length == 1)
            LogSource.LogWarning("No usable shield appearances were found in the item database.");

        _appearanceConfigBound = true;
        if (DebugLogging.Value)
        {
            LogSource.LogInfo(
                $"Loaded appearance choices: hair={hairOptions.Length}, beard={beardOptions.Length}, " +
                $"helmets={helmetOptions.Length - 1}, chest={chestOptions.Length - 1}, " +
                $"legs={legsOptions.Length - 1}, capes={capeOptions.Length - 1}, " +
                $"melee weapons={meleeWeaponOptions.Length - 1}, bows={bowOptions.Length - 1}, " +
                $"shields={shieldOptions.Length - 1}.");
        }
    }

    private static void BindShieldAppearances()
    {
        foreach (string prefabName in SummonShieldPrefabs)
        {
            string key = $"{prefabName} Appearance";
            ShieldAppearances.Add(prefabName, BindPrefabChoice(
                key,
                "Default",
                $"Appearance for summons carrying {prefabName}; Default keeps the original shield. " +
                "This does not change combat or add shields to summons.",
                "Equipment",
                LegacyValue("Shield Replacements", key, "Default")));
        }
    }

    private static void AddSynchronizedConfigEntry<T>(ConfigEntry<T> configEntry)
    {
        ServerConfigSync.AddConfigEntry(configEntry).SynchronizedConfig = true;
    }

    private static ConfigEntry<string> BindPrefabChoice(
        string key,
        string defaultValue,
        string description,
        string section = "Appearance",
        string? legacyFallback = null)
    {
        string initialValue = LegacyValue(section, key, legacyFallback ?? defaultValue);
        ConfigEntry<string> configEntry = PluginConfig.Bind(
            Section,
            key,
            initialValue,
            new ConfigDescription(description, new DeferredPrefabChoices(defaultValue)));
        AddSynchronizedConfigEntry(configEntry);
        return configEntry;
    }

    private static void SetPrefabOptions(ConfigEntry<string> entry, string[] options)
    {
        var choices = (DeferredPrefabChoices)entry.Description.AcceptableValues;
        if (options.Length == 0)
            options = new[] { choices.Fallback };
        choices.SetOptions(options);
        if (!choices.IsValid(entry.Value))
        {
            LogSource.LogWarning($"Configured {entry.Definition.Key} value '{entry.Value}' is unavailable.");
            if (ServerConfigSync.IsSourceOfTruth)
                entry.Value = Array.IndexOf(options, choices.Fallback) >= 0 ? choices.Fallback : options[0];
        }
    }

    private sealed class DeferredPrefabChoices : AcceptableValueList<string>
    {
        private string[] _options;
        private bool _ready;

        internal DeferredPrefabChoices(string defaultValue) : base(defaultValue)
        {
            Fallback = defaultValue;
            _options = new[] { defaultValue };
        }

        internal string Fallback { get; }
        public override string[] AcceptableValues => _options;
        public override object Clamp(object value) => _ready ? base.Clamp(value) : value;
        public override bool IsValid(object value) => !_ready || base.IsValid(value);

        internal void SetOptions(string[] options)
        {
            _options = options;
            _ready = true;
        }
    }

    private static string[] GetPrefabOptions(ObjectDB objectDatabase, PrefabChoice choice, string defaultValue)
    {
        HashSet<string> prefabNames = new(StringComparer.Ordinal);
        bool isHairOrBeard = choice is PrefabChoice.Hair or PrefabChoice.Beard;
        AddPrefabOptions(objectDatabase.m_items, prefabNames, choice);

        ItemDrop? defaultItem = objectDatabase.GetItemPrefab(defaultValue)?.GetComponent<ItemDrop>();
        if (!string.Equals(defaultValue, "None", StringComparison.OrdinalIgnoreCase) &&
            defaultItem != null)
        {
            prefabNames.Add(defaultValue);
        }

        List<string> options = new(prefabNames);
        if (isHairOrBeard)
        {
            options.Remove(defaultValue);
        }

        options.Sort(StringComparer.OrdinalIgnoreCase);
        if (isHairOrBeard)
        {
            if (prefabNames.Contains(defaultValue))
            {
                options.Insert(0, defaultValue);
            }
        }
        else
        {
            options.Insert(0, "None");
        }

        if (options.Count == 0)
        {
            LogSource.LogWarning($"No {choice} prefabs were found in the loaded prefab registry.");
        }

        return options.ToArray();
    }

    private static string[] GetMeleeWeaponOptions(ObjectDB objectDatabase)
    {
        HashSet<string> prefabNames = new(StringComparer.Ordinal);
        foreach (Recipe? recipe in objectDatabase.m_recipes)
        {
            ItemDrop? item = recipe?.m_item;
            if (item == null || IsExcludedPrefab(item.gameObject.name))
            {
                continue;
            }

            GameObject? prefab = objectDatabase.GetItemPrefab(item.gameObject.name);
            if (prefab != null && IsMeleeWeaponPrefab(prefab))
            {
                prefabNames.Add(prefab.name);
            }
        }

        GameObject? bronzeAxe = objectDatabase.GetItemPrefab("AxeBronze");
        if (bronzeAxe != null && IsMeleeWeaponPrefab(bronzeAxe))
        {
            prefabNames.Add(bronzeAxe.name);
        }

        GameObject? tankard = objectDatabase.GetItemPrefab("Tankard_dvergr");
        if (tankard != null && tankard.GetComponent<ItemDrop>() != null)
        {
            prefabNames.Add(tankard.name);
        }
        else
        {
            LogSource.LogWarning("Tankard_dvergr is unavailable in the item database; its appearance cannot be selected.");
        }

        List<string> options = new(prefabNames);
        options.Sort(StringComparer.OrdinalIgnoreCase);
        options.Insert(0, "Default");
        if (options.Count == 1)
        {
            LogSource.LogWarning("No melee weapon appearances were found in the item database.");
        }

        return options.ToArray();
    }

    private static bool IsMeleeWeaponPrefab(GameObject? prefab)
    {
        ItemDrop.ItemData.SharedData? data = prefab?.GetComponent<ItemDrop>()?.m_itemData?.m_shared;
        return IsMeleeWeaponData(data);
    }

    private static bool IsMeleeWeaponData(ItemDrop.ItemData.SharedData? data)
    {
        Attack? attack = data?.m_attack;
        return data?.m_itemType == ItemDrop.ItemData.ItemType.OneHandedWeapon &&
               attack != null &&
               !string.IsNullOrWhiteSpace(attack.m_attackAnimation) &&
               attack.m_attackProjectile == null;
    }

    private static string[] GetBowOptions(ObjectDB objectDatabase)
    {
        HashSet<string> prefabNames = new(StringComparer.Ordinal);
        foreach (GameObject? prefab in objectDatabase.m_items)
        {
            if (prefab != null && prefab.name.StartsWith("Bow", StringComparison.OrdinalIgnoreCase))
            {
                AddBowOption(prefab, prefabNames);
            }
        }

        foreach (Recipe? recipe in objectDatabase.m_recipes)
        {
            ItemDrop? item = recipe?.m_item;
            if (item != null)
            {
                AddBowOption(objectDatabase.GetItemPrefab(item.gameObject.name), prefabNames);
            }
        }

        List<string> options = new(prefabNames);
        options.Sort(StringComparer.OrdinalIgnoreCase);
        options.Insert(0, "Default");
        if (options.Count == 1)
        {
            LogSource.LogWarning("No player bow appearances were found in the item database.");
        }

        return options.ToArray();
    }

    private static void AddBowOption(GameObject? prefab, HashSet<string> prefabNames)
    {
        if (prefab == null || IsExcludedPrefab(prefab.name))
        {
            return;
        }

        ItemDrop.ItemData.SharedData? data = prefab.GetComponent<ItemDrop>()?.m_itemData?.m_shared;
        if (IsPlayerBowData(data))
        {
            prefabNames.Add(prefab.name);
        }
    }

    private static bool IsPlayerBowData(ItemDrop.ItemData.SharedData? data)
    {
        return data?.m_itemType == ItemDrop.ItemData.ItemType.Bow &&
               data.m_skillType == Skills.SkillType.Bows &&
               data.m_attack != null &&
               !string.IsNullOrWhiteSpace(data.m_attack.m_attackAnimation);
    }

    private static void AddPrefabOptions(
        IEnumerable<GameObject> prefabs,
        HashSet<string> prefabNames,
        PrefabChoice choice)
    {
        foreach (GameObject? prefab in prefabs)
        {
            if (prefab == null || IsExcludedPrefab(prefab.name) ||
                (choice == PrefabChoice.Shield && IsExcludedShieldPrefab(prefab.name)) ||
                string.Equals(prefab.name, "None", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            string itemType = prefab.GetComponent<ItemDrop>()?.m_itemData?.m_shared?.m_itemType.ToString() ?? string.Empty;
            bool matches = choice switch
            {
                PrefabChoice.Hair => prefab.name.StartsWith("Hair", StringComparison.Ordinal),
                PrefabChoice.Beard => prefab.name.StartsWith("Beard", StringComparison.Ordinal),
                PrefabChoice.Helmet => itemType == "Helmet",
                PrefabChoice.Chest => itemType == "Chest",
                PrefabChoice.Legs => itemType == "Legs",
                PrefabChoice.Cape => itemType == "Shoulder",
                PrefabChoice.Shield => itemType == "Shield",
                _ => false
            };
            if (matches)
            {
                prefabNames.Add(prefab.name);
            }
        }
    }

    private static bool IsExcludedShieldPrefab(string prefabName)
    {
        return string.Equals(prefabName, "Axe1h_JotunWarrior 1", StringComparison.OrdinalIgnoreCase) ||
               string.Equals(prefabName, "Axe1h_JotunWarrior1", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsExcludedPrefab(string prefabName)
    {
        foreach (string prefix in ExcludedPrefabPrefixes)
        {
            if (prefabName.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private enum PrefabChoice
    {
        Hair,
        Beard,
        Helmet,
        Chest,
        Legs,
        Cape,
        Shield
    }
}

[HarmonyPatch(typeof(ZNetScene), "Awake")]
internal static class RegisterSummonNpcPatch
{
    private const string SourceSummonPrefabName = "Skeleton_Friendly";
    private const string StaffPrefabName = "StaffSkeleton";
    private const string PlayerPrefabName = "Player";
    private static GameObject? _cloneContainer;
    private static ZNetScene? _registeredScene;
    private static bool _registrationComplete;
    private static bool _waitingForServerConfigLogged;

    private static void Postfix(ZNetScene __instance)
    {
        DeadRaiser.TryBindAppearanceConfig();

        if (!DeadRaiser.ServerConfigSync.InitialSyncDone)
        {
            if (!_waitingForServerConfigLogged)
            {
                DeadRaiser.LogSource.LogInfo(
                    "Waiting for the server configuration sync before registering the custom summon.");
                _waitingForServerConfigLogged = true;
            }

            return;
        }

        TryRegister(__instance);
    }

    internal static void TryRegister(ZNetScene scene)
    {
        if (!DeadRaiser.AppearanceConfigBound)
            return;
        if (ReferenceEquals(_registeredScene, scene) && _registrationComplete)
        {
            return;
        }

        _registrationComplete = false;
        if (!DeadRaiser.EnableMod.Value)
        {
            DeadRaiser.LogSource.LogInfo(
                "Dead Raiser changes are disabled by the server configuration; vanilla summon behavior is unchanged.");
            _registeredScene = scene;
            _registrationComplete = true;
            return;
        }

        GameObject? sourceSummon = scene.GetPrefab(SourceSummonPrefabName);
        GameObject? playerPrefab = scene.GetPrefab(PlayerPrefabName);
        GameObject? staffPrefab = scene.GetPrefab(StaffPrefabName);

        if (sourceSummon == null || playerPrefab == null || staffPrefab == null)
        {
            DeadRaiser.LogSource.LogWarning(
                "Could not find the vanilla Player, StaffSkeleton, or Skeleton_Friendly prefab; the Dead Raiser is unchanged.");
            return;
        }

        GameObject? clone = scene.GetPrefab(DeadRaiser.SummonPrefabName);
        if (clone == null)
        {
            int bodyModelIndex = string.Equals(
                DeadRaiser.BodyType.Value,
                "Female",
                StringComparison.OrdinalIgnoreCase) ? 1 : 0;
            clone = CreateSummonPrefab(sourceSummon, playerPrefab, bodyModelIndex);
            if (clone == null)
            {
                return;
            }

            if (!RegisterPrefab(scene, clone))
            {
                Object.Destroy(clone);
                return;
            }
        }

        ItemDrop? staffItem = staffPrefab.GetComponent<ItemDrop>();
        GameObject? attackProjectile = staffItem?.m_itemData?.m_shared?.m_attack?.m_attackProjectile;
        SpawnAbility? spawnAbility = attackProjectile != null
            ? attackProjectile.GetComponent<SpawnAbility>()
            : null;

        if (spawnAbility == null || spawnAbility.m_spawnPrefab == null)
        {
            DeadRaiser.LogSource.LogWarning(
                "Could not find the Dead Raiser SpawnAbility; the Dead Raiser is unchanged.");
            return;
        }

        bool replacedPrefab = false;
        GameObject[] spawnPrefabs = (GameObject[])spawnAbility.m_spawnPrefab.Clone();
        for (int i = 0; i < spawnPrefabs.Length; i++)
        {
            if (spawnPrefabs[i] == null || spawnPrefabs[i].name != SourceSummonPrefabName)
            {
                continue;
            }

            spawnPrefabs[i] = clone;
            replacedPrefab = true;
        }

        if (!replacedPrefab)
        {
            DeadRaiser.LogSource.LogWarning(
                "The Dead Raiser no longer references Skeleton_Friendly; leaving its spawn unchanged.");
            return;
        }

        spawnAbility.m_spawnPrefab = spawnPrefabs;
        DeadRaiser.LogSource.LogInfo(
            "Dead Raiser now spawns the configured custom summon with vanilla friendly-skeleton behavior.");
        _registeredScene = scene;
        _registrationComplete = true;
    }

    private static GameObject? CreateSummonPrefab(
        GameObject sourceSummon,
        GameObject playerPrefab,
        int bodyModelIndex)
    {
        VisEquipment? summonVisuals = sourceSummon.GetComponent<VisEquipment>();
        if (summonVisuals?.m_bodyModel == null)
        {
            DeadRaiser.LogSource.LogWarning(
                "Could not find the vanilla summon body model; the Dead Raiser is unchanged.");
            return null;
        }

        Transform container = GetCloneContainer();
        GameObject clone = Object.Instantiate(sourceSummon, container);
        clone.name = DeadRaiser.SummonPrefabName;
        SummonNpcMarker marker = clone.AddComponent<SummonNpcMarker>();

        Character? character = clone.GetComponent<Character>();
        VisEquipment? cloneVisuals = clone.GetComponent<VisEquipment>();
        if (character == null || cloneVisuals?.m_bodyModel == null)
        {
            Object.Destroy(clone);
            DeadRaiser.LogSource.LogWarning(
                "The friendly skeleton prefab is missing its Character or VisEquipment component; the Dead Raiser is unchanged.");
            return null;
        }

        character.m_name = "NPC";
        if (DeadRaiser.UsesSkeletonBody)
        {
            VisEquipment? playerVisualsForMount = playerPrefab.GetComponent<VisEquipment>();
            marker.PlayerHelmetMount = CreatePlayerHelmetMount(playerVisualsForMount, cloneVisuals);
            marker.ChestOverlay = SkeletonChestOverlay.Create(playerVisualsForMount, cloneVisuals);
            if (DeadRaiser.DebugLogging.Value)
            {
                DeadRaiser.LogSource.LogInfo(
                    "Using the vanilla skeleton body and equipment mounts for the summoned NPC.");
            }
            return clone;
        }

        VisEquipment? playerVisuals = playerPrefab.GetComponent<VisEquipment>();
        if (playerVisuals?.m_bodyModel == null ||
            playerVisuals.m_models == null || playerVisuals.m_models.Length <= bodyModelIndex ||
            playerVisuals.m_models[bodyModelIndex].m_mesh == null ||
            playerVisuals.m_bodyModel.rootBone == null ||
            playerVisuals.m_bodyModel.sharedMaterials.Length == 0)
        {
            Object.Destroy(clone);
            DeadRaiser.LogSource.LogWarning(
                "Could not find the player and summon body models; the Dead Raiser is unchanged.");
            return null;
        }

        SkinnedMeshRenderer sourceBody = playerVisuals.m_bodyModel;
        VisEquipment.PlayerModel playerModel = playerVisuals.m_models[bodyModelIndex];
        Mesh playerBodyMesh = playerModel.m_mesh;
        Material[] playerBodyMaterials = GetBodyMaterials(
            sourceBody,
            playerModel,
            bodyModelIndex,
            playerBodyMesh.subMeshCount);
        if (sourceBody.bones.Length != playerBodyMesh.bindposes.Length ||
            playerBodyMaterials.Length != playerBodyMesh.subMeshCount)
        {
            Object.Destroy(clone);
            DeadRaiser.LogSource.LogWarning(
                $"The {DeadRaiser.BodyType.Value} body mesh is incompatible with the player rig " +
                $"(bones={sourceBody.bones.Length}, bind poses={playerBodyMesh.bindposes.Length}, " +
                $"materials={playerBodyMaterials.Length}, submeshes={playerBodyMesh.subMeshCount}); " +
                "the Dead Raiser is unchanged.");
            return null;
        }

        Transform[] playerBones = sourceBody.bones;
        if (playerBones.Length == 0)
        {
            Object.Destroy(clone);
            DeadRaiser.LogSource.LogWarning(
                "The player body model has no animation bones; the Dead Raiser is unchanged.");
            return null;
        }

        SummonAppearance.CopyDefaultHairColor(playerVisuals, cloneVisuals);

        Transform? cloneRootBone = FindMatchingBone(
            sourceBody.rootBone,
            cloneVisuals.m_bodyModel.rootBone,
            sourceBody.rootBone);
        if (cloneRootBone == null)
        {
            Object.Destroy(clone);
            DeadRaiser.LogSource.LogWarning(
                "Could not match the player and cloned-skeleton animation rigs; the Dead Raiser is unchanged.");
            return null;
        }

        Transform[] cloneBones = new Transform[playerBones.Length];
        for (int i = 0; i < playerBones.Length; i++)
        {
            Transform? cloneBone = FindMatchingBone(
                sourceBody.rootBone,
                cloneVisuals.m_bodyModel.rootBone,
                playerBones[i]);
            if (cloneBone == null)
            {
                Object.Destroy(clone);
                DeadRaiser.LogSource.LogWarning(
                    $"Could not map player bone '{playerBones[i]?.name}' to the cloned skeleton; the Dead Raiser is unchanged.");
                return null;
            }

            cloneBones[i] = cloneBone;
        }

        SkinnedMeshRenderer targetBody = cloneVisuals.m_bodyModel;
        targetBody.sharedMesh = playerBodyMesh;
        targetBody.sharedMaterials = playerBodyMaterials;
        targetBody.rootBone = cloneRootBone;
        targetBody.bones = cloneBones;
        targetBody.localBounds = sourceBody.localBounds;
        targetBody.updateWhenOffscreen = true;
        targetBody.enabled = true;
        Transform? playerHelmetMount = CreatePlayerHelmetMount(playerVisuals, cloneVisuals);
        if (playerHelmetMount != null)
        {
            cloneVisuals.m_helmet = playerHelmetMount;
        }

        if (DeadRaiser.DebugLogging.Value)
        {
            DeadRaiser.LogSource.LogInfo(
                $"Configured {DeadRaiser.BodyType.Value} summon body mesh '{targetBody.sharedMesh.name}' with {cloneBones.Length} cloned bones and bounds {targetBody.localBounds}.");
        }

        return clone;
    }

    private static Transform? CreatePlayerHelmetMount(VisEquipment? playerVisuals, VisEquipment cloneVisuals)
    {
        Transform? sourceHelmetMount = playerVisuals?.m_helmet;
        Transform? sourceRoot = playerVisuals?.m_bodyModel?.rootBone;
        Transform? targetRoot = cloneVisuals.m_bodyModel?.rootBone;
        Transform? cloneHelmetParent = sourceHelmetMount != null
            ? FindMatchingBone(sourceRoot, targetRoot, sourceHelmetMount.parent)
            : null;
        if (cloneHelmetParent == null || sourceHelmetMount == null)
        {
            DeadRaiser.LogSource.LogWarning(
                "Could not map the player's helmet mount to the cloned skeleton rig; keeping the skeleton's helmet mount.");
            return null;
        }

        GameObject helmetMountObject = new("SummonNPC_SummonHelmetMount");
        Transform helmetMount = helmetMountObject.transform;
        helmetMount.SetParent(cloneHelmetParent, false);
        helmetMount.localPosition = sourceHelmetMount.localPosition;
        helmetMount.localRotation = sourceHelmetMount.localRotation;
        helmetMount.localScale = sourceHelmetMount.localScale;
        if (DeadRaiser.DebugLogging.Value)
        {
            DeadRaiser.LogSource.LogInfo(
                $"Created the summon helmet attachment from the player mount offset at '{cloneHelmetParent.name}'.");
        }
        return helmetMount;
    }

    private static Material[] GetBodyMaterials(
        SkinnedMeshRenderer sourceBody,
        VisEquipment.PlayerModel playerModel,
        int bodyModelIndex,
        int subMeshCount)
    {
        Material[] sourceMaterials = sourceBody.sharedMaterials;
        if (bodyModelIndex == 0 && sourceMaterials.Length == subMeshCount)
        {
            return sourceMaterials;
        }

        Material? baseMaterial = playerModel.m_baseMaterial;
        if (baseMaterial == null && sourceMaterials.Length > 0)
        {
            baseMaterial = sourceMaterials[0];
        }

        if (baseMaterial == null)
        {
            return Array.Empty<Material>();
        }

        Material[] materials = new Material[subMeshCount];
        for (int i = 0; i < materials.Length; i++)
        {
            materials[i] = baseMaterial;
        }

        return materials;
    }

    private static Transform GetCloneContainer()
    {
        if (_cloneContainer != null)
        {
            return _cloneContainer.transform;
        }

        GameObject container = new GameObject("SummonNPC_ClonedPrefabs");
        container.SetActive(false);
        Object.DontDestroyOnLoad(container);
        _cloneContainer = container;
        return container.transform;
    }

    internal static Transform? FindMatchingBone(Transform? sourceRoot, Transform? targetRoot, Transform? sourceBone)
    {
        if (sourceRoot == null || targetRoot == null || sourceBone == null)
        {
            return null;
        }

        if (sourceBone == sourceRoot)
        {
            return targetRoot;
        }

        List<string> path = new();
        Transform? current = sourceBone;
        while (current != null && current != sourceRoot)
        {
            path.Add(current.name);
            current = current.parent;
        }

        if (current != sourceRoot)
        {
            return null;
        }

        Transform? target = targetRoot;
        for (int i = path.Count - 1; i >= 0; i--)
        {
            target = target?.Find(path[i]);
            if (target == null)
            {
                return null;
            }
        }

        return target;
    }

    private static bool RegisterPrefab(ZNetScene scene, GameObject prefab)
    {
        var namedPrefabsField = AccessTools.Field(typeof(ZNetScene), "m_namedPrefabs");
        if (namedPrefabsField?.GetValue(scene) is not IDictionary namedPrefabs)
        {
            DeadRaiser.LogSource.LogWarning(
                "Could not access the prefab hash registry; the Dead Raiser is unchanged.");
            return false;
        }

        int prefabHash = scene.GetPrefabHash(prefab);
        if (prefabHash == 0)
        {
            DeadRaiser.LogSource.LogWarning(
                "Could not calculate the custom summon prefab hash; the Dead Raiser is unchanged.");
            return false;
        }

        if (!scene.m_prefabs.Contains(prefab))
        {
            scene.m_prefabs.Add(prefab);
        }

        namedPrefabs[prefabHash] = prefab;
        return true;
    }
}

internal sealed class SummonNpcMarker : MonoBehaviour
{
    public Transform? PlayerHelmetMount;
    public SkeletonChestOverlay? ChestOverlay;
}

[HarmonyPatch(typeof(VisEquipment), "SetRightHandEquipped")]
internal static class SummonMeleeWeaponAppearancePatch
{
    private static void Prefix(VisEquipment __instance, ref int hash)
    {
        if (SummonAppearance.IsSummon(__instance.gameObject) &&
            !string.Equals(DeadRaiser.MeleeWeapon.Value, "Default", StringComparison.OrdinalIgnoreCase) &&
            SummonAppearance.TryGetPrefabHash("skeleton_sword2", out int swordHash) &&
            hash == swordHash &&
            SummonAppearance.TryGetPrefabHash(DeadRaiser.MeleeWeapon.Value, out int weaponHash))
        {
            hash = weaponHash;
        }
    }
}

[HarmonyPatch(typeof(VisEquipment), "SetLeftHandEquipped")]
internal static class SummonLeftHandAppearancePatch
{
    private static void Prefix(VisEquipment __instance, ref int hash, ref int variant)
    {
        if (!SummonAppearance.IsSummon(__instance.gameObject) || hash == 0)
        {
            return;
        }

        GameObject? original = ObjectDB.instance?.GetItemPrefab(hash);
        if (original == null)
        {
            return;
        }

        ConfigEntry<string> setting;
        if (string.Equals(original.name, "skeleton_bow2", StringComparison.Ordinal))
        {
            setting = DeadRaiser.BowPrefab;
        }
        else if (!DeadRaiser.ShieldAppearances.TryGetValue(original.name, out setting))
        {
            return;
        }

        if (string.Equals(setting.Value, "Default", StringComparison.OrdinalIgnoreCase) ||
            !SummonAppearance.TryGetPrefabHash(setting.Value, out int replacementHash) ||
            replacementHash == hash)
        {
            return;
        }

        hash = replacementHash;
        variant = 0;
    }
}

internal static class SummonAppearance
{
    private const string AssignedNpcNameZdoKey = "SummonNPC_NpcName";
    private static readonly Dictionary<string, int> PrefabHashes = new(StringComparer.Ordinal);
    private static readonly HashSet<string> MissingPrefabWarnings = new(StringComparer.Ordinal);
    private static readonly FieldInfo? HairItemField = AccessTools.Field(typeof(VisEquipment), "m_hairItem");
    private static readonly FieldInfo? BeardItemField = AccessTools.Field(typeof(VisEquipment), "m_beardItem");
    private static readonly FieldInfo? HelmetHideHairField = AccessTools.Field(typeof(VisEquipment), "m_helmetHideHair");
    private static readonly FieldInfo? HelmetHideBeardField = AccessTools.Field(typeof(VisEquipment), "m_helmetHideBeard");
    private static readonly MethodInfo? HairEquippedMethod = AccessTools.Method(typeof(VisEquipment), "SetHairEquipped");
    private static readonly MethodInfo? BeardEquippedMethod = AccessTools.Method(typeof(VisEquipment), "SetBeardEquipped");
    private static readonly MethodInfo? HairItemSelectionMethod = AccessTools.Method(typeof(VisEquipment), "GetHairItem");
    private static readonly Type? AccessoryType = typeof(VisEquipment).Assembly.GetType(
        "ItemDrop+ItemData+AccessoryType");
    private static readonly object? HairAccessoryType = GetAccessoryType("Hair");
    private static readonly object? BeardAccessoryType = GetAccessoryType("Beard");
    private static bool _invalidHairColorWarningLogged;
    private static bool _invalidSkinColorWarningLogged;
    private static bool _missingHairItemFieldWarningLogged;
    private static bool _missingBeardItemFieldWarningLogged;
    private static bool _missingHairEquippedMethodWarningLogged;
    private static bool _missingBeardEquippedMethodWarningLogged;
    private static bool _missingHelmetHairSettingsWarningLogged;

    internal static bool IsSummon(GameObject gameObject)
    {
        return gameObject.GetComponent<SummonNpcMarker>() != null ||
               gameObject.name.StartsWith(DeadRaiser.SummonPrefabName, StringComparison.Ordinal);
    }

    internal static void InitializeAssignedName(Tameable tameable)
    {
        TryGetAssignedName(tameable);
    }

    internal static string GetAssignedName(Tameable tameable, string fallback)
    {
        return TryGetAssignedName(tameable) ?? fallback;
    }

    private static string? TryGetAssignedName(Tameable tameable)
    {
        ZNetView? networkView = tameable.GetComponent<ZNetView>();
        if (networkView == null || !networkView.IsValid())
        {
            return null;
        }

        ZDO? zdo = networkView.GetZDO();
        if (zdo == null)
        {
            return null;
        }

        string name = zdo.GetString(AssignedNpcNameZdoKey, string.Empty);
        if (string.IsNullOrWhiteSpace(name) && networkView.IsOwner())
        {
            string? selected = SelectNpcName();
            if (selected != null)
            {
                name = selected;
                zdo.Set(AssignedNpcNameZdoKey, name);
            }
        }

        if (!string.IsNullOrWhiteSpace(name) && networkView.IsOwner() &&
            !string.Equals(zdo.GetString(ZDOVars.s_tamedName, string.Empty), name, StringComparison.Ordinal))
        {
            zdo.Set(ZDOVars.s_tamedName, name);
        }

        if (string.IsNullOrWhiteSpace(name))
        {
            return null;
        }

        // Valheim groups summons by Character.m_name when enforcing the staff's summon limit.
        return name;
    }

    internal static void CopyDefaultHairColor(VisEquipment source, VisEquipment target)
    {
        var hairColorField = AccessTools.Field(typeof(VisEquipment), "m_hairColor");
        if (hairColorField?.GetValue(source) is Vector3 hairColor)
        {
            target.SetHairColor(hairColor);
            return;
        }

        DeadRaiser.LogSource.LogWarning(
            "Could not read the vanilla default hair color; the summon will keep its current hair color.");
    }

    internal static bool TryGetConfiguredPrefabHash(string prefabName, out int hash)
    {
        if (IsNone(prefabName))
        {
            hash = 0;
            return true;
        }

        return TryGetPrefabHash(prefabName.Trim(), out hash);
    }

    internal static bool IsNone(string prefabName)
    {
        return string.IsNullOrWhiteSpace(prefabName) ||
            string.Equals(prefabName.Trim(), "None", StringComparison.OrdinalIgnoreCase);
    }

    internal static bool CanApplyConfiguredPrefab(string prefabName)
    {
        return !IsNone(prefabName) &&
            TryGetConfiguredPrefabHash(prefabName, out _);
    }

    internal static void PrepareConfiguredHairAndBeard(VisEquipment visuals)
    {
        if (TryGetConfiguredPrefabHash(DeadRaiser.HairPrefab.Value, out int hairHash))
        {
            if (HairItemField != null)
            {
                HairItemField.SetValue(visuals, hairHash);
            }
            else if (!_missingHairItemFieldWarningLogged)
            {
                DeadRaiser.LogSource.LogWarning(
                    "Could not access VisEquipment.m_hairItem; configured hair may not be applied.");
                _missingHairItemFieldWarningLogged = true;
            }
        }

        if (TryGetConfiguredPrefabHash(DeadRaiser.BeardPrefab.Value, out int beardHash))
        {
            if (BeardItemField != null)
            {
                BeardItemField.SetValue(visuals, beardHash);
            }
            else if (!_missingBeardItemFieldWarningLogged)
            {
                DeadRaiser.LogSource.LogWarning(
                    "Could not access VisEquipment.m_beardItem; configured beard may not be applied.");
                _missingBeardItemFieldWarningLogged = true;
            }
        }
    }

    internal static void ApplyConfiguredHairAndBeard(VisEquipment visuals)
    {
        PrepareConfiguredHairAndBeard(visuals);

        if (TryGetConfiguredPrefabHash(DeadRaiser.HairPrefab.Value, out int hairHash))
        {
            if (HairEquippedMethod != null)
            {
                if (HairEquippedMethod.Invoke(visuals, new object[] { hairHash }) is true &&
                    DeadRaiser.DebugLogging.Value)
                {
                    DeadRaiser.LogSource.LogInfo(
                        $"Applied hair prefab '{DeadRaiser.HairPrefab.Value}'.");
                }
            }
            else if (!_missingHairEquippedMethodWarningLogged)
            {
                DeadRaiser.LogSource.LogWarning(
                    "Could not access VisEquipment.SetHairEquipped; configured hair may not be applied.");
                _missingHairEquippedMethodWarningLogged = true;
            }
        }

        if (TryGetConfiguredPrefabHash(DeadRaiser.BeardPrefab.Value, out int beardHash))
        {
            if (BeardEquippedMethod != null)
            {
                if (BeardEquippedMethod.Invoke(visuals, new object[] { beardHash }) is true &&
                    DeadRaiser.DebugLogging.Value)
                {
                    DeadRaiser.LogSource.LogInfo(
                        $"Applied beard prefab '{DeadRaiser.BeardPrefab.Value}'.");
                }
            }
            else if (!_missingBeardEquippedMethodWarningLogged)
            {
                DeadRaiser.LogSource.LogWarning(
                    "Could not access VisEquipment.SetBeardEquipped; configured beard may not be applied.");
                _missingBeardEquippedMethodWarningLogged = true;
            }
        }
    }

    internal static int GetHelmetAdjustedAccessoryHash(VisEquipment visuals, int configuredHash, bool beard)
    {
        FieldInfo? hideTypeField = beard ? HelmetHideBeardField : HelmetHideHairField;
        object? accessoryType = beard ? BeardAccessoryType : HairAccessoryType;
        if (HairItemSelectionMethod == null || hideTypeField == null || accessoryType == null)
        {
            if (!_missingHelmetHairSettingsWarningLogged)
            {
                DeadRaiser.LogSource.LogWarning(
                    "Could not access Valheim's helmet hair settings; configured hair or beard may clip through helmets.");
                _missingHelmetHairSettingsWarningLogged = true;
            }

            return configuredHash;
        }

        object? hideType = hideTypeField.GetValue(visuals);
        object? selectedHash = HairItemSelectionMethod.Invoke(
            visuals,
            new[] { hideType!, (object)configuredHash, accessoryType });
        if (selectedHash is int hash)
        {
            return hash;
        }

        throw new InvalidOperationException("Valheim's GetHairItem method did not return an accessory prefab hash.");
    }

    internal static void ApplyConfiguredHairColor(VisEquipment visuals)
    {
        if (TryGetConfiguredHairColor(out Color hairColor))
        {
            visuals.SetHairColor(new Vector3(hairColor.r, hairColor.g, hairColor.b));
        }
    }

    internal static bool TryGetPrefabHash(string prefabName, out int hash)
    {
        if (PrefabHashes.TryGetValue(prefabName, out hash))
        {
            return true;
        }

        ZNetScene? scene = ZNetScene.instance;
        GameObject? prefab = ObjectDB.instance?.GetItemPrefab(prefabName) ?? scene?.GetPrefab(prefabName);
        if (scene == null || prefab == null)
        {
            WarnMissingPrefab(prefabName);
            hash = 0;
            return false;
        }

        hash = scene.GetPrefabHash(prefab);
        if (hash == 0)
        {
            WarnMissingPrefab(prefabName);
            return false;
        }

        PrefabHashes[prefabName] = hash;
        if (DeadRaiser.DebugLogging.Value)
        {
            DeadRaiser.LogSource.LogInfo($"Using '{prefabName}' for summon appearance.");
        }
        return true;
    }

    // Returns null when the vanilla random names should be used.
    private static string? SelectNpcName()
    {
        List<string> names = new();
        foreach (string candidate in DeadRaiser.NpcNames.Value.Split(','))
        {
            string name = candidate.Trim();
            if (name.Length > 0 && !string.Equals(name, "Default", StringComparison.OrdinalIgnoreCase))
            {
                names.Add(name);
            }
        }

        return names.Count == 0 ? null : names[UnityEngine.Random.Range(0, names.Count)];
    }

    private static bool TryGetConfiguredHairColor(out Color color)
    {
        string value = DeadRaiser.HairColor.Value.Trim();
        if (string.Equals(value, "Default", StringComparison.OrdinalIgnoreCase))
        {
            color = default;
            return false;
        }

        if (TryParseHexColor(value, out color))
        {
            return true;
        }

        if (!_invalidHairColorWarningLogged)
        {
            DeadRaiser.LogSource.LogWarning(
                $"Invalid Hair Color '{value}'; use 'Default' or a hex value such as #AABBCC.");
            _invalidHairColorWarningLogged = true;
        }

        color = default;
        return false;
    }

    internal static Color GetConfiguredSkinColor()
    {
        string value = DeadRaiser.SkinColor.Value.Trim();
        if (TryParseHexColor(value, out Color color))
        {
            return color;
        }

        if (!_invalidSkinColorWarningLogged)
        {
            DeadRaiser.LogSource.LogWarning(
                $"Invalid Skin Color '{value}'; use a hex value such as #A6A6A6. Keeping the default skin tone.");
            _invalidSkinColorWarningLogged = true;
        }

        return new Color(0.65f, 0.65f, 0.65f, 1f);
    }

    private static bool TryParseHexColor(string value, out Color color)
    {
        if ((value.Length == 7 || value.Length == 9) &&
            value[0] == '#' &&
            ColorUtility.TryParseHtmlString(value, out color))
        {
            return true;
        }

        color = default;
        return false;
    }

    private static object? GetAccessoryType(string name)
    {
        return AccessoryType != null && Enum.IsDefined(AccessoryType, name)
            ? Enum.Parse(AccessoryType, name)
            : null;
    }

    private static void WarnMissingPrefab(string prefabName)
    {
        if (MissingPrefabWarnings.Add(prefabName))
        {
            DeadRaiser.LogSource.LogWarning(
                $"Could not resolve appearance prefab '{prefabName}'; leaving that visual unchanged.");
        }
    }
}

[HarmonyPatch(typeof(VisEquipment), "SetChestEquipped")]
internal static class ApplySummonChestArmorPatch
{
    private static void Prefix(VisEquipment __instance, ref int hash)
    {
        if (SummonAppearance.IsSummon(__instance.gameObject) &&
            SummonAppearance.TryGetConfiguredPrefabHash(DeadRaiser.ChestPrefab.Value, out int armorHash))
        {
            hash = armorHash;
        }
    }

    private static void Postfix(VisEquipment __instance, int hash, bool __result)
    {
        if (__result && DeadRaiser.UsesSkeletonBody &&
            SummonAppearance.IsSummon(__instance.gameObject))
        {
            __instance.GetComponent<SummonNpcMarker>()?.ChestOverlay?.ApplyArmor(hash);
        }
    }
}

internal sealed class SkeletonChestOverlay : MonoBehaviour
{
    private static readonly HashSet<string> OverlayChestPrefabs = new(StringComparer.Ordinal)
    {
        "ArmorBronzeChest", "ArmorLeatherChest", "ArmorPaddedCuirass", "ArmorRagsChest",
        "ArmorTrollLeatherChest", "ArmorDress1", "ArmorDress2", "ArmorDress3", "ArmorDress4",
        "ArmorDress5", "ArmorDress6", "ArmorDress7", "ArmorDress8", "ArmorDress9", "ArmorDress10"
    };
    private static readonly int ChestTexture = Shader.PropertyToID("_ChestTex");
    private static readonly int ChestBump = Shader.PropertyToID("_ChestBumpMap");
    [SerializeField] private Shader? _shader;
    private Material? _material;

    internal static SkeletonChestOverlay? Create(VisEquipment? player, VisEquipment skeleton)
    {
        SkinnedMeshRenderer? playerBody = player?.m_bodyModel;
        SkinnedMeshRenderer? skeletonBody = skeleton.m_bodyModel;
        if (playerBody == null || skeletonBody == null || player?.m_models == null ||
            player.m_models.Length == 0 || player.m_models[0].m_mesh == null)
        {
            DeadRaiser.LogSource.LogWarning("Cannot create skeleton chest overlay: body data is unavailable.");
            return null;
        }

        Mesh sourceMesh = player.m_models[0].m_mesh;
        Transform[] sourceBones = playerBody.bones;
        if (!sourceMesh.isReadable || sourceMesh.subMeshCount == 0 ||
            sourceBones.Length != sourceMesh.bindposeCount)
        {
            DeadRaiser.LogSource.LogWarning("Cannot create skeleton chest overlay: player mesh is incompatible.");
            return null;
        }

        Transform[] bones = new Transform[sourceBones.Length];
        bool[] spineBones = new bool[sourceBones.Length];
        for (int i = 0; i < sourceBones.Length; i++)
        {
            Transform? bone = RegisterSummonNpcPatch.FindMatchingBone(
                playerBody.rootBone, skeletonBody.rootBone, sourceBones[i]);
            if (bone == null)
            {
                DeadRaiser.LogSource.LogWarning(
                    $"Cannot create skeleton chest overlay: player bone '{sourceBones[i]?.name}' is missing.");
                return null;
            }

            bones[i] = bone;
            spineBones[i] = sourceBones[i].name.IndexOf("spine", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        BoneWeight[] weights = sourceMesh.boneWeights;
        int[] sourceTriangles = sourceMesh.GetTriangles(0);
        List<int> triangles = new();
        for (int i = 0; i + 2 < sourceTriangles.Length; i += 3)
        {
            int a = sourceTriangles[i];
            int b = sourceTriangles[i + 1];
            int c = sourceTriangles[i + 2];
            if (IsTorsoVertex(a, weights, spineBones) ||
                IsTorsoVertex(b, weights, spineBones) ||
                IsTorsoVertex(c, weights, spineBones))
            {
                triangles.Add(a);
                triangles.Add(b);
                triangles.Add(c);
            }
        }

        if (triangles.Count == 0)
        {
            DeadRaiser.LogSource.LogWarning("Cannot create skeleton chest overlay: no torso triangles were found.");
            return null;
        }

        Mesh mesh = Object.Instantiate(sourceMesh);
        mesh.name = "SummonNPC_ChestOverlay";
        mesh.subMeshCount = 1;
        mesh.SetTriangles(triangles, 0);

        GameObject overlayObject = new("SummonNPC_ChestOverlay");
        Transform overlayTransform = overlayObject.transform;
        overlayTransform.SetParent(skeletonBody.transform.parent, false);
        overlayTransform.localPosition = skeletonBody.transform.localPosition;
        overlayTransform.localRotation = skeletonBody.transform.localRotation;
        overlayTransform.localScale = skeletonBody.transform.localScale;
        SkinnedMeshRenderer renderer = overlayObject.AddComponent<SkinnedMeshRenderer>();
        renderer.sharedMesh = mesh;
        renderer.rootBone = skeletonBody.rootBone;
        renderer.bones = bones;
        renderer.localBounds = playerBody.localBounds;
        renderer.updateWhenOffscreen = true;
        renderer.enabled = false;
        if (DeadRaiser.DebugLogging.Value)
        {
            DeadRaiser.LogSource.LogInfo(
                $"Created skeleton chest overlay with {triangles.Count / 3} torso triangles.");
        }
        SkeletonChestOverlay overlay = overlayObject.AddComponent<SkeletonChestOverlay>();
        overlay._shader = skeletonBody.sharedMaterial != null ? skeletonBody.sharedMaterial.shader : null;
        return overlay;
    }

    private static bool IsTorsoVertex(int index, BoneWeight[] weights, bool[] spineBones)
    {
        if (index < 0 || index >= weights.Length)
        {
            return false;
        }

        BoneWeight weight = weights[index];
        float spineWeight = BoneContribution(weight.boneIndex0, weight.weight0, spineBones) +
            BoneContribution(weight.boneIndex1, weight.weight1, spineBones) +
            BoneContribution(weight.boneIndex2, weight.weight2, spineBones) +
            BoneContribution(weight.boneIndex3, weight.weight3, spineBones);
        return spineWeight >= 0.25f;
    }

    private static float BoneContribution(int index, float weight, bool[] spineBones)
    {
        return index >= 0 && index < spineBones.Length && spineBones[index] ? weight : 0f;
    }

    internal void ApplyArmor(int hash)
    {
        SkinnedMeshRenderer renderer = GetComponent<SkinnedMeshRenderer>();
        renderer.enabled = false;
        if (hash == 0)
        {
            return;
        }

        GameObject? prefab = ObjectDB.instance?.GetItemPrefab(hash);
        if (prefab == null)
        {
            DeadRaiser.LogSource.LogWarning($"Cannot apply skeleton chest overlay: missing armor hash {hash}.");
            return;
        }

        if (!OverlayChestPrefabs.Contains(prefab.name) &&
            !prefab.name.StartsWith("ArmorTunic", StringComparison.Ordinal))
        {
            return;
        }

        Material? armorMaterial = prefab.GetComponent<ItemDrop>()?.m_itemData?.m_shared?.m_armorMaterial;
        Texture? texture = armorMaterial != null && armorMaterial.HasProperty(ChestTexture)
            ? armorMaterial.GetTexture(ChestTexture)
            : null;
        if (texture == null)
        {
            DeadRaiser.LogSource.LogWarning(
                $"Cannot apply skeleton chest overlay: '{prefab.name}' has no chest texture.");
            return;
        }

        if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null)
        {
            return;
        }

        if (_material == null)
        {
            if (_shader == null || !_shader.isSupported)
            {
                DeadRaiser.LogSource.LogWarning(
                    "Cannot apply skeleton chest overlay: the skeleton shader is unavailable.");
                return;
            }

            _material = new Material(_shader);
            _material.SetFloat("_Cutoff", 0.3f);
            renderer.sharedMaterial = _material;
        }

        _material.mainTexture = texture;
        _material.SetTexture("_BumpMap",
            armorMaterial != null && armorMaterial.HasProperty(ChestBump)
                ? armorMaterial.GetTexture(ChestBump)
                : null);
        renderer.enabled = true;
        if (DeadRaiser.DebugLogging.Value)
        {
            DeadRaiser.LogSource.LogInfo($"Applied skeleton chest overlay for '{prefab.name}'.");
        }
    }

    private void OnDestroy()
    {
        if (_material != null)
        {
            Object.Destroy(_material);
        }
    }
}

[HarmonyPatch(typeof(VisEquipment), "SetHelmetEquipped")]
internal static class ApplySummonHelmetPatch
{
    private static readonly Vector3 SkeletonHelmetOffset = new(0f, 0.1f, -0.06f);
    private static readonly FieldInfo? HelmetItemInstanceField =
        AccessTools.Field(typeof(VisEquipment), "m_helmetItemInstance");
    private static readonly HashSet<string> LoggedHelmetFits = new();
    private static bool _missingHelmetInstanceWarningLogged;

    private static void Prefix(VisEquipment __instance, ref int hash)
    {
        if (SummonAppearance.IsSummon(__instance.gameObject) &&
            SummonAppearance.TryGetConfiguredPrefabHash(DeadRaiser.HelmetPrefab.Value, out int helmetHash))
        {
            hash = helmetHash;
        }
    }

    private static void Postfix(VisEquipment __instance, bool __result)
    {
        if (!__result ||
            !SummonAppearance.IsSummon(__instance.gameObject) ||
            !DeadRaiser.UsesSkeletonBody ||
            !SummonAppearance.TryGetConfiguredPrefabHash(DeadRaiser.HelmetPrefab.Value, out int helmetHash))
        {
            return;
        }

        GameObject? helmetPrefab = ObjectDB.instance?.GetItemPrefab(helmetHash);
        if (helmetPrefab == null)
        {
            return;
        }

        if (HelmetItemInstanceField?.GetValue(__instance) is not GameObject helmetInstance)
        {
            if (!_missingHelmetInstanceWarningLogged)
            {
                DeadRaiser.LogSource.LogWarning(
                    "Could not access the equipped helmet instance; skeleton helmet fit was not adjusted.");
                _missingHelmetInstanceWarningLogged = true;
            }

            return;
        }

        Transform helmetTransform = helmetInstance.transform;
        SummonNpcMarker? marker = __instance.GetComponent<SummonNpcMarker>();
        bool hasEquipOffset = helmetPrefab.transform.Find("equipoffset") != null;
        Vector3 helmetOffset = SkeletonHelmetOffset;
        if (helmetTransform.parent == __instance.m_helmet)
        {
            if (!hasEquipOffset)
            {
                helmetTransform.localRotation =
                    Quaternion.Euler(0f, -90f, 0f) * helmetTransform.localRotation;

                if (marker != null && marker.PlayerHelmetMount != null)
                {
                    Vector3 up = __instance.transform.up;
                    float heightDifference = Vector3.Dot(
                        marker.PlayerHelmetMount.position - helmetTransform.position, up);
                    helmetTransform.position += up * heightDifference;
                }

                if (!string.Equals(helmetPrefab.name, "HelmetPadded", StringComparison.Ordinal))
                {
                    helmetOffset.z = 0f;
                }
            }

            switch (helmetPrefab.name)
            {
                case "HelmetBerserkerHood":
                case "HelmetBerserkerUndead":
                    helmetOffset.z += 0.03f;
                    break;
                case "HelmetYule":
                    helmetOffset.y += 0.03f;
                    break;
            }

            helmetTransform.position += __instance.transform.TransformVector(helmetOffset);
        }
        else
        {
            Transform reference = marker != null && marker.PlayerHelmetMount != null
                ? marker.PlayerHelmetMount.parent
                : __instance.transform;
            SkeletonHelmetBoneOffset offset = helmetInstance.AddComponent<SkeletonHelmetBoneOffset>();
            offset.Initialize(reference, __instance.transform.TransformVector(helmetOffset));
        }

        if (DeadRaiser.DebugLogging.Value && LoggedHelmetFits.Add(helmetPrefab.name))
        {
            DeadRaiser.LogSource.LogInfo(
                $"Skeleton helmet fit for '{helmetPrefab.name}': " +
                $"attachment={(helmetTransform.parent == __instance.m_helmet ? "rigid" : "skinned")}, " +
                $"equipoffset={hasEquipOffset}, adjustment={helmetOffset}.");
        }
    }
}

internal sealed class SkeletonHelmetBoneOffset : MonoBehaviour
{
    private readonly Dictionary<Transform, Transform> _boneProxies = new();
    private Transform _reference = null!;
    private Vector3 _localOffset;

    internal void Initialize(Transform reference, Vector3 worldOffset)
    {
        _reference = reference;
        _localOffset = reference.InverseTransformVector(worldOffset);

        foreach (SkinnedMeshRenderer renderer in GetComponentsInChildren<SkinnedMeshRenderer>())
        {
            Transform[] bones = renderer.bones;
            for (int i = 0; i < bones.Length; i++)
            {
                Transform bone = bones[i];
                if (bone == null)
                {
                    continue;
                }

                if (!_boneProxies.TryGetValue(bone, out Transform proxy))
                {
                    proxy = new GameObject("SummonNPC_HelmetBoneOffset").transform;
                    proxy.SetParent(bone, false);
                    proxy.position = bone.position + worldOffset;
                    _boneProxies.Add(bone, proxy);
                }

                bones[i] = proxy;
            }

            renderer.bones = bones;
        }

        if (_boneProxies.Count == 0)
        {
            DeadRaiser.LogSource.LogWarning(
                "Could not find skinned helmet bones; skeleton helmet fit was not adjusted.");
        }
    }

    private void LateUpdate()
    {
        Vector3 worldOffset = _reference.TransformVector(_localOffset);
        foreach (KeyValuePair<Transform, Transform> pair in _boneProxies)
        {
            if (pair.Key != null && pair.Value != null)
            {
                pair.Value.position = pair.Key.position + worldOffset;
            }
        }
    }

    private void OnDestroy()
    {
        foreach (Transform proxy in _boneProxies.Values)
        {
            if (proxy != null)
            {
                Object.Destroy(proxy.gameObject);
            }
        }
    }
}

[HarmonyPatch(typeof(VisEquipment), "SetLegEquipped")]
internal static class ApplySummonLegArmorPatch
{
    private static void Prefix(VisEquipment __instance, ref int hash)
    {
        if (SummonAppearance.IsSummon(__instance.gameObject) &&
            SummonAppearance.TryGetConfiguredPrefabHash(DeadRaiser.LegsPrefab.Value, out int armorHash))
        {
            hash = armorHash;
        }
    }
}

[HarmonyPatch(typeof(VisEquipment), "SetShoulderEquipped")]
internal static class ApplySummonCapePatch
{
    private static void Prefix(VisEquipment __instance, ref int hash, ref int variant, ref int quality)
    {
        if (SummonAppearance.IsSummon(__instance.gameObject) &&
            SummonAppearance.TryGetConfiguredPrefabHash(DeadRaiser.CapePrefab.Value, out int capeHash))
        {
            hash = capeHash;
            variant = 0;
            quality = 0;
        }
    }
}

[HarmonyPatch(typeof(VisEquipment), "SetHairEquipped")]
internal static class ApplySummonHairPatch
{
    private static void Prefix(VisEquipment __instance, ref int hash)
    {
        if (SummonAppearance.IsSummon(__instance.gameObject) &&
            !DeadRaiser.UsesSkeletonBody &&
            SummonAppearance.TryGetConfiguredPrefabHash(DeadRaiser.HairPrefab.Value, out int hairHash))
        {
            hash = SummonAppearance.GetHelmetAdjustedAccessoryHash(__instance, hairHash, beard: false);
        }
    }
}

[HarmonyPatch(typeof(VisEquipment), "SetBeardEquipped")]
internal static class ApplySummonBeardPatch
{
    private static void Prefix(VisEquipment __instance, ref int hash)
    {
        if (SummonAppearance.IsSummon(__instance.gameObject) &&
            !DeadRaiser.UsesSkeletonBody &&
            SummonAppearance.TryGetConfiguredPrefabHash(DeadRaiser.BeardPrefab.Value, out int beardHash))
        {
            hash = SummonAppearance.GetHelmetAdjustedAccessoryHash(__instance, beardHash, beard: true);
        }
    }
}

[HarmonyPatch(typeof(Tameable), "Awake")]
internal static class InitializeSummonNamePatch
{
    private static void Postfix(Tameable __instance)
    {
        if (SummonAppearance.IsSummon(__instance.gameObject))
        {
            SummonAppearance.InitializeAssignedName(__instance);
        }
    }
}

[HarmonyPatch(typeof(ZNetScene), "CreateObject")]
internal static class InitializeSummonNameAfterNetworkSpawnPatch
{
    private static void Postfix(GameObject __result)
    {
        if (__result != null && SummonAppearance.IsSummon(__result))
        {
            Tameable? tameable = __result.GetComponent<Tameable>();
            if (tameable != null)
            {
                SummonAppearance.InitializeAssignedName(tameable);
            }
        }
    }
}

[HarmonyPatch(typeof(Tameable), "GetName")]
internal static class SetSummonTamedNamePatch
{
    private static void Postfix(Tameable __instance, ref string __result)
    {
        if (SummonAppearance.IsSummon(__instance.gameObject))
        {
            __result = SummonAppearance.GetAssignedName(__instance, __result);
        }
    }
}

[HarmonyPatch(typeof(Tameable), "GetHoverName")]
internal static class SetSummonHoverNamePatch
{
    private static void Postfix(Tameable __instance, ref string __result)
    {
        if (SummonAppearance.IsSummon(__instance.gameObject))
        {
            __result = SummonAppearance.GetAssignedName(__instance, __result);
        }
    }
}

[HarmonyPatch(typeof(VisEquipment), "UpdateVisuals")]
internal static class ApplySummonSkinColorPatch
{
    private static readonly int SkinColorProperty = Shader.PropertyToID("_SkinColor");
    private static readonly MaterialPropertyBlock PropertyBlock = new();

    private static void Prefix(VisEquipment __instance)
    {
        if (SummonAppearance.IsSummon(__instance.gameObject) &&
            !DeadRaiser.UsesSkeletonBody)
        {
            SummonAppearance.PrepareConfiguredHairAndBeard(__instance);
        }
    }

    private static void Postfix(VisEquipment __instance)
    {
        if (!SummonAppearance.IsSummon(__instance.gameObject) ||
            DeadRaiser.UsesSkeletonBody)
        {
            return;
        }

        SummonAppearance.ApplyConfiguredHairAndBeard(__instance);
        SummonAppearance.ApplyConfiguredHairColor(__instance);

        SkinnedMeshRenderer? body = __instance.m_bodyModel;
        if (body == null)
        {
            return;
        }

        Mesh? mesh = body.sharedMesh;
        if (mesh == null)
        {
            return;
        }

        for (int i = 0; i < mesh.subMeshCount; i++)
        {
            body.GetPropertyBlock(PropertyBlock, i);
            PropertyBlock.SetColor(SkinColorProperty, SummonAppearance.GetConfiguredSkinColor());
            body.SetPropertyBlock(PropertyBlock, i);
        }
    }

}

[HarmonyPatch(typeof(VisEquipment), "SetupNpcHair")]
internal static class SuppressSummonHairPatch
{
    private static bool Prefix(VisEquipment __instance)
    {
        if (!SummonAppearance.IsSummon(__instance.gameObject) ||
            DeadRaiser.UsesSkeletonBody)
        {
            return true;
        }

        string hairPrefab = DeadRaiser.HairPrefab.Value;
        if (!SummonAppearance.CanApplyConfiguredPrefab(hairPrefab))
        {
            return false;
        }

        __instance.m_npcHairChance = 1f;
        return true;
    }
}

[HarmonyPatch(typeof(VisEquipment), "SetupNpcBeard")]
internal static class SuppressSummonBeardPatch
{
    private static bool Prefix(VisEquipment __instance)
    {
        if (!SummonAppearance.IsSummon(__instance.gameObject) ||
            DeadRaiser.UsesSkeletonBody)
        {
            return true;
        }

        string beardPrefab = DeadRaiser.BeardPrefab.Value;
        if (!SummonAppearance.CanApplyConfiguredPrefab(beardPrefab))
        {
            return false;
        }

        __instance.m_npcBeardChance = 1f;
        return true;
    }
}
