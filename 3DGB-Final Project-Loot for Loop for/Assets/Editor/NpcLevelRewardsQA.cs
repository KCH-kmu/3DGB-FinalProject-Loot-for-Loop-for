using System;
using System.IO;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEngine;

// NPC level reward checks. Every menu works on an isolated QA save profile (../.utmp/NpcRewardsQA),
// never on the player's own save.
public static class NpcLevelRewardsQA
{
    const string PathKey = "InventorySave.TestPath";
    static bool? savedBackground;
    static readonly (string id, InventoryUpgrade kind)[] Npcs =
    {
        ("donkey", InventoryUpgrade.Storage), ("fox", InventoryUpgrade.Store), ("stag", InventoryUpgrade.Mission),
        ("wolf", InventoryUpgrade.Weapon), ("shibainu", InventoryUpgrade.Guide), ("alpaca", InventoryUpgrade.Tailor), ("bull", InventoryUpgrade.Workshop), ("deer", InventoryUpgrade.Medical)
    };
    static void Require(bool ok, string message) { if (!ok) throw new Exception("NPC_REWARDS: FAIL " + message); }
    static void ResetProgress() => typeof(HideoutProgression).GetMethod("ResetSession", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, null);
    static T Asset<T>(string path) where T : UnityEngine.Object => AssetDatabase.LoadAssetAtPath<T>(path);
    static LootItemDefinition Item(string id) => Asset<LootItemDefinition>("Assets/Gameplay/InventoryItems/" + id + ".asset");

    static string NewProfile(int level)
    {
        string folder = Path.GetFullPath("../.utmp/NpcRewardsQA/" + DateTime.Now.ToString("HHmmss") + "-lv" + level);
        Directory.CreateDirectory(folder);
        SessionState.SetString(PathKey, Path.Combine(folder, "inventory.json")); ResetProgress();
        foreach (var npc in Npcs) Require(HideoutProgression.SetLevel(npc.id, npc.kind, level), "save level " + npc.id);
        return folder;
    }

    [MenuItem("Tools/Gameplay/NPC Rewards/Model Checks")]
    public static void ModelChecks()
    {
        if (EditorApplication.isPlaying) throw new Exception("Run outside play mode");
        string previous = SessionState.GetString(PathKey, "");
        var report = new StringBuilder();
        try
        {
            var weapons = Resources.Load<WeaponCatalog>("WeaponCatalog");
            WeaponDefinition Weapon(WeaponKind kind) { foreach (var w in weapons.weapons) if (w.kind == kind) return w; return null; }
            var rifleAmmo = Item("ammo_rifle"); var water = Item("water");
            var repeat = Asset<QuestDefinition>("Assets/Quests/Quest_RepeatKillRevolver.asset");

            NewProfile(1);
            Require(Mathf.Approximately(NpcLevelRewards.ReloadMultiplier, 1) && NpcLevelRewards.MagazineCapacity(Weapon(WeaponKind.Revolver)) == 6, "Lv1 weapon");
            Require(NpcLevelRewards.BuyPrice(rifleAmmo) == rifleAmmo.buyPrice && NpcLevelRewards.BuyPrice(water) == water.buyPrice, "Lv1 prices");
            Require(Mathf.Approximately(NpcLevelRewards.VisionRadiusMultiplier, 1) && Mathf.Approximately(NpcLevelRewards.VitalsDrainMultiplier, 1) && !NpcLevelRewards.ShowsEnemiesOnMap, "Lv1 guide");
            Require(Mathf.Approximately(NpcLevelRewards.SprintSpeedMultiplier, 1) && Mathf.Approximately(NpcLevelRewards.MaxStaminaMultiplier, 1) && NpcLevelRewards.BagCapacity(Resources.Load<LootItemDefinition>("StarterBackpack")) == 16, "Lv1 tailor + workshop");
            Require(Mathf.Approximately(NpcLevelRewards.HealingUseMultiplier, 1) && NpcLevelRewards.MaxHealthBonus == 0 && Mathf.Approximately(ItemUseTiming.Seconds(Item("medkit")), 5.6f), "Lv1 medical");
            Require(NpcLevelRewards.RepeatKillGoal(repeat) == 6, "Lv1 kill goal 6");
            report.AppendLine($"Lv1: reload x{NpcLevelRewards.ReloadMultiplier:0.###}, revolver mag 6, rifle ammo {NpcLevelRewards.BuyPrice(rifleAmmo)} G, vision x{NpcLevelRewards.VisionRadiusMultiplier:0.##}, kills {NpcLevelRewards.RepeatKillGoal(repeat)}");

            NewProfile(3);
            Require(Mathf.Approximately(NpcLevelRewards.ReloadMultiplier, .95f), "Lv3 reload -5%");
            Require(NpcLevelRewards.BuyPrice(Item("ammo_rifle")) == 9, "Lv3 ammo -10%");
            Require(Mathf.Approximately(NpcLevelRewards.VisionRadiusMultiplier, 1.06f) && Mathf.Approximately(NpcLevelRewards.VitalsDrainMultiplier, .95f * .94f), "Lv3 guide + workshop");
            Require(Mathf.Approximately(NpcLevelRewards.SprintSpeedMultiplier, 1.05f) && Mathf.Approximately(NpcLevelRewards.WalkSpeedMultiplier, 1.05f) && Mathf.Approximately(NpcLevelRewards.MaxStaminaMultiplier, 1.1f), "Lv3 tailor + workshop");
            Require(Mathf.Approximately(NpcLevelRewards.HealingUseMultiplier, .95f) && NpcLevelRewards.MaxHealthBonus == 10 && !NpcLevelRewards.RegeneratesOutOfCombat, "Lv3 medical");
            Require(NpcLevelRewards.RepeatKillGoal(repeat) == 5, "Lv3 kill goal 5");
            report.AppendLine($"Lv3: reload x{NpcLevelRewards.ReloadMultiplier:0.###}, rifle ammo {NpcLevelRewards.BuyPrice(rifleAmmo)} G, vision x{NpcLevelRewards.VisionRadiusMultiplier:0.##}, drain x{NpcLevelRewards.VitalsDrainMultiplier:0.##}, kills {NpcLevelRewards.RepeatKillGoal(repeat)}");

            NewProfile(6);
            Require(NpcLevelRewards.RepeatKillGoal(repeat) == 4, "Lv6 kill goal 4");
            NewProfile(9);
            Require(Mathf.Approximately(NpcLevelRewards.ReloadMultiplier, .8f) && NpcLevelRewards.MagazineCapacity(Weapon(WeaponKind.Revolver)) == 6, "Lv9 reload -20%, no magazine yet");
            Require(NpcLevelRewards.RepeatKillGoal(repeat) == 3, "Lv9 kill goal 3");
            Require(Mathf.Approximately(NpcLevelRewards.VitalsDrainMultiplier, .85f * .76f) && !NpcLevelRewards.ShowsEnemiesOnMap, "Lv9 guide + workshop");
            Require(Mathf.Approximately(NpcLevelRewards.SprintSpeedMultiplier, 1.2f) && NpcLevelRewards.BagCapacity(Resources.Load<LootItemDefinition>("StarterBackpack")) == 16 && !NpcLevelRewards.CanUseItemsWhileRunning, "Lv9 tailor + workshop");
            Require(Mathf.Approximately(NpcLevelRewards.HealingUseMultiplier, .8f) && NpcLevelRewards.MaxHealthBonus == 30 && !NpcLevelRewards.RegeneratesOutOfCombat, "Lv9 medical");
            report.AppendLine($"Lv9: reload x{NpcLevelRewards.ReloadMultiplier:0.###}, rifle ammo {NpcLevelRewards.BuyPrice(rifleAmmo)} G, drain x{NpcLevelRewards.VitalsDrainMultiplier:0.##}, kills {NpcLevelRewards.RepeatKillGoal(repeat)}");

            NewProfile(10);
            Require(Mathf.Approximately(NpcLevelRewards.ReloadMultiplier, .8f), "Lv10 reload stays -20%");
            Require(NpcLevelRewards.MagazineCapacity(Weapon(WeaponKind.Revolver)) == 8 && NpcLevelRewards.MagazineCapacity(Weapon(WeaponKind.Shotgun)) == 11 &&
                NpcLevelRewards.MagazineCapacity(Weapon(WeaponKind.Rifle)) == 40 && NpcLevelRewards.MagazineCapacity(Weapon(WeaponKind.SubmachineGun)) == 40, "Lv10 magazines +1/3");
            // Store max (-10%) and three ammo milestones (-30%): 10 G x 0.9 x 0.7 = 6.3 -> 6 G.
            Require(NpcLevelRewards.BuyPrice(rifleAmmo) == 6 && NpcLevelRewards.BuyPrice(water) == 27, "Lv10 prices");
            Require(Mathf.Approximately(NpcLevelRewards.VisionRadiusMultiplier, 1.27f) && NpcLevelRewards.ShowsEnemiesOnMap, "Lv10 guide");
            var gun = new WeaponState(Weapon(WeaponKind.Revolver), new LootInventory(3), -1, true);
            var enemyGun = new WeaponState(Weapon(WeaponKind.Revolver), new LootInventory(3));
            Require(gun.Capacity == 8 && gun.Loaded == 8 && enemyGun.Capacity == 6, "Player magazine grows, enemy magazine does not");
            report.AppendLine($"Lv10: reload x{NpcLevelRewards.ReloadMultiplier:0.###}, mags 8/11/40/40, rifle ammo {NpcLevelRewards.BuyPrice(rifleAmmo)} G, water {NpcLevelRewards.BuyPrice(water)} G, vision x{NpcLevelRewards.VisionRadiusMultiplier:0.##}, map on");
            var bag = Resources.Load<LootItemDefinition>("StarterBackpack");
            Require(new PlayerInventoryState(bag).Bag.Capacity == 20 && NpcLevelRewards.BagCapacity(bag) == 20, "Lv10 backpack +4");
            Require(Mathf.Approximately(NpcLevelRewards.SprintSpeedMultiplier, 1.2f) && Mathf.Approximately(NpcLevelRewards.WalkSpeedMultiplier, 1.15f), "Lv10 tailor speeds");
            Require(Mathf.Approximately(NpcLevelRewards.WorkshopDrainMultiplier, .73f) && Mathf.Approximately(NpcLevelRewards.VitalsDrainMultiplier, .85f * .73f), "Lv10 drain");
            Require(Mathf.Approximately(NpcLevelRewards.MaxStaminaMultiplier, 1.3f) && NpcLevelRewards.CanUseItemsWhileRunning, "Lv10 workshop");
            report.AppendLine($"Lv10: run x{NpcLevelRewards.SprintSpeedMultiplier:0.###}, walk x{NpcLevelRewards.WalkSpeedMultiplier:0.##}, bag {NpcLevelRewards.BagCapacity(bag)}, drain x{NpcLevelRewards.VitalsDrainMultiplier:0.####}, stamina x{NpcLevelRewards.MaxStaminaMultiplier:0.#}, items while running");
            Require(Mathf.Approximately(NpcLevelRewards.HealingUseMultiplier, .8f) && Mathf.Approximately(ItemUseTiming.Seconds(Item("medkit")), 4.48f) &&
                Mathf.Approximately(ItemUseTiming.Seconds(Item("water")), 2.4f) && NpcLevelRewards.MaxHealthBonus == 30 && NpcLevelRewards.RegeneratesOutOfCombat, "Lv10 medical");
            report.AppendLine($"Lv10: medkit {ItemUseTiming.Seconds(Item("medkit")):0.##}s (base 5.6s, water unchanged 2.4s), max health +{NpcLevelRewards.MaxHealthBonus}, regen 1 HP / 5 s out of combat");
            StaminaChecks(report);
            Debug.Log("NPC_REWARDS_MODEL: PASS\n" + report);
        }
        finally { SessionState.SetString(PathKey, previous); ResetProgress(); }
    }

    // Play-test profiles. The editor keeps using the QA save until "Restore Normal Profile".
    [MenuItem("Tools/Gameplay/NPC Rewards/Use QA Profile (all Lv1)")]
    public static void UseLv1() => UseProfile(1);
    [MenuItem("Tools/Gameplay/NPC Rewards/Use QA Profile (all Lv10)")]
    public static void UseLv10() => UseProfile(10);
    static void UseProfile(int level)
    {
        if (EditorApplication.isPlaying) throw new Exception("Choose the QA profile outside play mode");
        Debug.Log("NPC_REWARDS_QA: profile Lv" + level + " at " + NewProfile(level));
    }

    [MenuItem("Tools/Gameplay/NPC Rewards/Restore Normal Profile")]
    public static void RestoreProfile()
    {
        SessionState.EraseString(PathKey); ResetProgress();
        Debug.Log("NPC_REWARDS_QA: normal profile restored (" + PlayerInventory.SavePath + ")");
    }

    // In play mode: fires one shot, starts a reload, and starts using a medkit at 40 health, then reports.
    [MenuItem("Tools/Gameplay/NPC Rewards/Play Probe - Act")]
    public static void PlayAct()
    {
        var inventory = UnityEngine.Object.FindAnyObjectByType<PlayerInventory>();
        Require(EditorApplication.isPlaying && inventory, "Enter play mode first");
        // Keep the game running while the editor window is not focused, so timers advance.
        if (savedBackground == null) savedBackground = Application.runInBackground;
        Application.runInBackground = true;
        var weapon = inventory.Weapons ? inventory.Weapons.Current : null;
        if (weapon != null)
        {
            inventory.Pockets.Add(weapon.Definition.ammunition, 30);
            weapon.Tick(Time.time, true, true, false);
            bool reloading = weapon.StartReload(Time.time);
            Debug.Log($"NPC_REWARDS_PLAY: shot fired, loaded {weapon.Loaded}/{weapon.Capacity}, reload started {reloading}, " +
                $"reload {weapon.ReloadDue - weapon.ReloadStartedAt:0.###}s (base {weapon.Definition.reloadSeconds:0.###}s)");
            weapon.CancelActions(Time.time);
        }
        var health = inventory.GetComponent<RaidHealth>();
        health.health = 40;
        inventory.Pockets.Add(Item("medkit"), 1);
        int slot = -1; foreach (var stack in inventory.Pockets.Stacks) if (stack.item == Item("medkit")) slot = stack.Slot;
        bool started = inventory.UsePocket(slot);
        Debug.Log($"NPC_REWARDS_PLAY: medkit use started {started}, using {inventory.IsUsingItem}, health {health.health}, use time {ItemUseTiming.Seconds(Item("medkit")):0.##}s");
    }

    [MenuItem("Tools/Gameplay/NPC Rewards/Play Probe - Report")]
    public static void PlayReport()
    {
        var inventory = UnityEngine.Object.FindAnyObjectByType<PlayerInventory>();
        Require(EditorApplication.isPlaying && inventory, "Enter play mode first");
        var weapon = inventory.Weapons ? inventory.Weapons.Current : null;
        var map = UnityEngine.Object.FindAnyObjectByType<RaidRouteDirector>();
        // The report ends a probe: restore the background setting the act changed.
        if (savedBackground != null) { Application.runInBackground = savedBackground.Value; savedBackground = null; }
        var vision = Shader.GetGlobalVector("_CutawaySettings");
        var health = inventory.GetComponent<RaidHealth>();
        var mover = inventory.GetComponent<TopDownPlayer>(); var vitals = inventory.GetComponent<PlayerVitals>();
        Debug.Log($"NPC_REWARDS_PLAY: scene {inventory.gameObject.scene.name}, save {PlayerInventory.SavePath}\n" +
            $"weapon {(weapon == null ? "none" : weapon.Definition.kind + " " + weapon.Loaded + "/" + weapon.Capacity)}, reload x{NpcLevelRewards.ReloadMultiplier:0.###}\n" +
            $"health {health.health}/{health.maxHealth}, using item {inventory.IsUsingItem} ({inventory.ItemUseProgress:0.##}), medkits {inventory.Pockets.Count(Item("medkit"))}\n" +
            $"map {(map ? "red dots " + map.MapEnemyDots + ", enemies alive " + CountEnemies() : "no route map")}\n" +
            $"vision circles player {vision.x:0.####} / pointer {vision.y:0.####} (x{NpcLevelRewards.VisionRadiusMultiplier:0.##})\n" +
            $"pockets {inventory.Pockets.Capacity}, secure {inventory.Secure.Capacity}, sell box {inventory.SellBox.Capacity}, bag {inventory.Bag.Capacity}\n" +
            $"walk {mover.WalkSpeed:0.##} / run {mover.RunSpeed:0.##} m/s, stamina {vitals.Stamina:0}/{vitals.MaxStamina:0}, busy (walk only) {mover.IsBusy}, health {health.health}/{health.maxHealth} in combat {health.InCombat}, fullness {vitals.Hunger:0} water {vitals.Hydration:0}, drain x{NpcLevelRewards.VitalsDrainMultiplier:0.###}");
    }

    // Stamina rules on a temporary player object (needs and stamina are reset afterwards).
    static void StaminaChecks(StringBuilder report)
    {
        Require(Mathf.Approximately(PlayerVitals.NeedMultiplier(100), 1.2f) && Mathf.Approximately(PlayerVitals.NeedMultiplier(80), 1.2f) &&
            Mathf.Approximately(PlayerVitals.NeedMultiplier(50), .95f) && Mathf.Approximately(PlayerVitals.NeedMultiplier(20), .7f) &&
            Mathf.Approximately(PlayerVitals.NeedMultiplier(19.9f), .5f) && Mathf.Approximately(PlayerVitals.NeedMultiplier(0), .5f), "Need multipliers");
        var go = new GameObject("StaminaQA") { hideFlags = HideFlags.HideAndDontSave };
        try
        {
            var vitals = go.AddComponent<PlayerVitals>();
            vitals.staminaRecoveryDelay = 0;
            float max = vitals.MaxStamina;
            Require(Mathf.Approximately(vitals.Stamina, max) && vitals.CanRun, "Starts full");
            vitals.TickStamina(true, 1); Require(Mathf.Approximately(vitals.Stamina, max - 20), "Running spends 20/s");
            for (int i = 0; i < 10; i++) vitals.TickStamina(true, 1);
            Require(vitals.Stamina == 0 && !vitals.CanRun, "Out of breath at 0");
            PlayerVitals.SetNeeds(100, 100); vitals.TickStamina(false, 1);
            Require(Mathf.Approximately(vitals.Stamina, 18) && !vitals.CanRun, "Hydrated recovery 15 x 1.2");
            vitals.TickStamina(false, 1); Require(vitals.CanRun, "Runs again from 25%");
            for (int i = 0; i < 20; i++) vitals.TickStamina(true, 1);
            PlayerVitals.SetNeeds(100, 10); vitals.TickStamina(false, 1);
            Require(Mathf.Approximately(vitals.Stamina, 7.5f), "Thirsty recovery 15 x 0.5");
            PlayerVitals.SetNeeds(50, 50);
            Require(Mathf.Approximately(vitals.RunSpeedMultiplier, .95f) && Mathf.Approximately(vitals.StaminaRecoveryMultiplier, .95f), "Half needs x0.95");
            Require(Mathf.Approximately(vitals.WalkSpeedMultiplier, .95f), "Half fullness slows walking");
            PlayerVitals.SetNeeds(100, 100); Require(Mathf.Approximately(vitals.WalkSpeedMultiplier, 1f), "Walking gets no fullness bonus");
            PlayerVitals.SetNeeds(10, 100); Require(Mathf.Approximately(vitals.WalkSpeedMultiplier, .5f), "Hungry walking x0.5");
            report.AppendLine($"Stamina: max {max:0}, run -20/s, recovery 15/s x(1.2 / 0.7-1.2 / 0.5) by water, run speed x(1.2 / 0.7-1.2 / 0.5) by fullness");
        }
        finally { UnityEngine.Object.DestroyImmediate(go); PlayerVitals.ResetNeeds(); }
    }

    // ---- Run test: holds Shift + W/S through the input system and measures real movement. ----
    static readonly System.Collections.Generic.List<string> runLog = new System.Collections.Generic.List<string>();
    static int runPhase; static double phaseStart; static Vector3 lastPosition; static float movedDistance; static double phaseBegan;
    static UnityEngine.InputSystem.InputSettings.BackgroundBehavior oldInputBackground;
    static UnityEngine.InputSystem.InputSettings.EditorInputBehaviorInPlayMode oldEditorInput;
    static bool oldRunBackground;
    static readonly string[] PhaseNames = { "full needs, run", "full needs, rest", "needs 10%, run", "needs 10%, rest", "using medkit, run", "reloading, run", "run until out of breath", "out of breath, run" };
    static readonly float[] PhaseSeconds = { 2, 2, 1.5f, 2, 1.2f, 1, 6, 1 };

    [MenuItem("Tools/Gameplay/NPC Rewards/Play Probe - Run Test")]
    public static void RunTest()
    {
        var inventory = UnityEngine.Object.FindAnyObjectByType<PlayerInventory>();
        Require(EditorApplication.isPlaying && inventory, "Enter play mode first");
        oldRunBackground = Application.runInBackground; Application.runInBackground = true;
        oldInputBackground = UnityEngine.InputSystem.InputSystem.settings.backgroundBehavior;
        oldEditorInput = UnityEngine.InputSystem.InputSystem.settings.editorInputBehaviorInPlayMode;
        UnityEngine.InputSystem.InputSystem.settings.backgroundBehavior = UnityEngine.InputSystem.InputSettings.BackgroundBehavior.IgnoreFocus;
        UnityEngine.InputSystem.InputSystem.settings.editorInputBehaviorInPlayMode = UnityEngine.InputSystem.InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
        runLog.Clear(); runPhase = -1; NextPhase(inventory);
        EditorApplication.update -= RunTick; EditorApplication.update += RunTick;
    }

    static void Keys(params UnityEngine.InputSystem.Key[] keys)
        => UnityEngine.InputSystem.InputSystem.QueueStateEvent(UnityEngine.InputSystem.Keyboard.current, new UnityEngine.InputSystem.LowLevel.KeyboardState(keys));

    static void NextPhase(PlayerInventory inventory)
    {
        runPhase++; phaseStart = phaseBegan = EditorApplication.timeSinceStartup; movedDistance = 0;
        lastPosition = inventory.transform.position;
        if (runPhase >= PhaseNames.Length) { FinishRun("NPC_REWARDS_RUN: done"); return; }
        var vitals = inventory.GetComponent<PlayerVitals>();
        if (runPhase == 0) PlayerVitals.SetNeeds(100, 100);
        if (runPhase == 2) PlayerVitals.SetNeeds(10, 10);
        if (runPhase == 4)
        {
            PlayerVitals.SetNeeds(100, 100);
            inventory.GetComponent<RaidHealth>().health = 40;
            inventory.Pockets.Add(Item("medkit"), 1);
            int slot = -1; foreach (var stack in inventory.Pockets.Stacks) if (stack.item == Item("medkit")) slot = stack.Slot;
            inventory.UsePocket(slot);
        }
        if (runPhase == 5)
        {
            inventory.CancelItemUse();
            var weapon = inventory.Weapons.Current;
            inventory.Pockets.Add(weapon.Definition.ammunition, 30);
            weapon.Tick(Time.time, true, true, false); weapon.StartReload(Time.time);
        }
        if (runPhase == 6) inventory.Weapons.Current.CancelActions(Time.time);
        bool rest = runPhase == 1 || runPhase == 3;
        // Alternate direction so the player stays near the start.
        var dir = runPhase % 2 == 0 ? UnityEngine.InputSystem.Key.W : UnityEngine.InputSystem.Key.S;
        if (rest) Keys(); else Keys(UnityEngine.InputSystem.Key.LeftShift, dir);
        runLog.Add($"[{PhaseNames[runPhase]}] start stamina {vitals.Stamina:0.#}/{vitals.MaxStamina:0}");
    }

    static void RunTick()
    {
        var inventory = UnityEngine.Object.FindAnyObjectByType<PlayerInventory>();
        if (!EditorApplication.isPlaying || !inventory) { FinishRun("NPC_REWARDS_RUN: FAIL play mode ended"); return; }
        var mover = inventory.GetComponent<TopDownPlayer>(); var vitals = inventory.GetComponent<PlayerVitals>();
        Vector3 delta = inventory.transform.position - lastPosition; delta.y = 0;
        movedDistance += delta.magnitude; lastPosition = inventory.transform.position;
        // Phase 6 ends as soon as the player is out of breath.
        if (runPhase == 6 && !vitals.CanRun) phaseStart = 0;
        if (EditorApplication.timeSinceStartup - phaseStart < PhaseSeconds[runPhase]) return;
        float speed = movedDistance / Mathf.Max(.01f, (float)(EditorApplication.timeSinceStartup - phaseBegan));
        runLog.Add($"    -> avg {speed:0.##} m/s (walk {mover.WalkSpeed:0.##}, run {mover.RunSpeed:0.##}), running {mover.IsRunning}, busy {mover.IsBusy}, " +
            $"stamina {vitals.Stamina:0.#}/{vitals.MaxStamina:0}, can run {vitals.CanRun}, using item {inventory.IsUsingItem}, reloading {inventory.Weapons.Current?.IsReloading}");
        NextPhase(inventory);
    }

    static void FinishRun(string result)
    {
        EditorApplication.update -= RunTick;
        if (UnityEngine.InputSystem.Keyboard.current != null) Keys();
        Application.runInBackground = oldRunBackground;
        UnityEngine.InputSystem.InputSystem.settings.backgroundBehavior = oldInputBackground;
        UnityEngine.InputSystem.InputSystem.settings.editorInputBehaviorInPlayMode = oldEditorInput;
        PlayerVitals.ResetNeeds();
        Debug.Log(result + "\n" + string.Join("\n", runLog));
    }

    // Sets health to 50 to watch out-of-combat regeneration (의무실 max level).
    [MenuItem("Tools/Gameplay/NPC Rewards/Play Probe - Set Health 50")]
    public static void SetHealth50()
    {
        var inventory = UnityEngine.Object.FindAnyObjectByType<PlayerInventory>();
        Require(EditorApplication.isPlaying && inventory, "Enter play mode first");
        Application.runInBackground = true;
        var health = inventory.GetComponent<RaidHealth>(); health.health = 50;
        Debug.Log($"NPC_REWARDS_PLAY: health set 50/{health.maxHealth} at {Time.time:0.#}s, last combat {health.LastCombatTime:0.#}s");
    }

    // Drains 60/min for 3 s and reports the change (none expected in the hideout). Rates are restored afterwards.
    static double drainEnd; static float drainHunger, drainWater, oldHungerRate, oldWaterRate;
    [MenuItem("Tools/Gameplay/NPC Rewards/Play Probe - Drain Test")]
    public static void DrainTest()
    {
        var vitals = UnityEngine.Object.FindAnyObjectByType<PlayerVitals>();
        Require(EditorApplication.isPlaying && vitals, "Enter play mode first");
        Application.runInBackground = true;
        PlayerVitals.SetNeeds(100, 100);
        oldHungerRate = vitals.hungerPerMinute; oldWaterRate = vitals.hydrationPerMinute;
        vitals.hungerPerMinute = vitals.hydrationPerMinute = 60;
        drainHunger = vitals.Hunger; drainWater = vitals.Hydration; drainEnd = EditorApplication.timeSinceStartup + 3;
        EditorApplication.update -= DrainTick; EditorApplication.update += DrainTick;
    }
    static void DrainTick()
    {
        if (EditorApplication.timeSinceStartup < drainEnd) return;
        EditorApplication.update -= DrainTick;
        var vitals = UnityEngine.Object.FindAnyObjectByType<PlayerVitals>();
        if (!vitals) return;
        vitals.hungerPerMinute = oldHungerRate; vitals.hydrationPerMinute = oldWaterRate;
        Debug.Log($"NPC_REWARDS_DRAIN: scene {vitals.gameObject.scene.name}, 3 s at 60/min x{NpcLevelRewards.VitalsDrainMultiplier:0.###}: " +
            $"fullness {drainHunger:0.#} -> {vitals.Hunger:0.#}, water {drainWater:0.#} -> {vitals.Hydration:0.#}");
        PlayerVitals.ResetNeeds();
    }

    static int CountEnemies()
    {
        int alive = 0;
        foreach (var enemy in UnityEngine.Object.FindObjectsByType<RaidEnemyHealth>(FindObjectsInactive.Exclude)) if (enemy.Health > 0) alive++;
        return alive;
    }
}
