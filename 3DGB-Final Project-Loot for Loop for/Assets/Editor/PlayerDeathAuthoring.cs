using System;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using Object = UnityEngine.Object;

// Adds the soldier's Death take to the player controller: a "Dead" bool enters it from any state,
// and every other any-state transition is blocked while Dead is set.
public static class PlayerDeathAuthoring
{
    const string Model = "Assets/ThirdParty/ToonShooter/Characters/FBX/Character_Soldier.fbx";
    const string ClipPath = "Assets/Gameplay/PlayerShooting/Soldier_Death.anim";

    [MenuItem("Tools/Gameplay/Player Shooting/Apply Death Animation")]
    public static void Apply()
    {
        if (Application.isPlaying) throw new InvalidOperationException("Use Edit mode.");
        var source = AssetDatabase.LoadAllAssetsAtPath(Model).OfType<AnimationClip>().Single(c => c.name == "CharacterArmature|Death");
        var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(ClipPath);
        if (!clip) { clip = Object.Instantiate(source); AssetDatabase.CreateAsset(clip, ClipPath); }
        else EditorUtility.CopySerialized(source, clip);
        clip.name = "Soldier_Death";
        var settings = AnimationUtility.GetAnimationClipSettings(clip);
        settings.loopTime = false; AnimationUtility.SetAnimationClipSettings(clip, settings);
        EditorUtility.SetDirty(clip);

        var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(PlayerShootingAuthoring.ControllerPath);
        if (!controller) throw new InvalidOperationException("Player controller missing.");
        Undo.RegisterCompleteObjectUndo(controller, "Add player death state");
        if (!controller.parameters.Any(p => p.name == "Dead")) controller.AddParameter("Dead", AnimatorControllerParameterType.Bool);
        var machine = controller.layers[0].stateMachine;
        var death = machine.states.Select(s => s.state).FirstOrDefault(s => s.name == "Death");
        if (!death) death = machine.AddState("Death", new Vector3(720, 90));
        death.motion = clip; death.speed = 1; death.writeDefaultValues = true;
        foreach (var transition in machine.anyStateTransitions.ToArray())
        {
            if (transition.destinationState == death) { machine.RemoveAnyStateTransition(transition); continue; }
            if (!transition.conditions.Any(c => c.parameter == "Dead")) transition.AddCondition(AnimatorConditionMode.IfNot, 0, "Dead");
        }
        var enter = machine.AddAnyStateTransition(death);
        enter.hasExitTime = false; enter.hasFixedDuration = true; enter.duration = .1f; enter.canTransitionToSelf = false;
        enter.AddCondition(AnimatorConditionMode.If, 0, "Dead");
        EditorUtility.SetDirty(death); EditorUtility.SetDirty(machine); EditorUtility.SetDirty(controller);
        AssetDatabase.SaveAssets();
        Debug.Log($"PLAYER_DEATH_APPLIED: Death {clip.length:0.##}s, {machine.anyStateTransitions.Length} any-state transitions");
    }
}

public static class PlayerDeathProbe
{
    // Play mode only: kills the player to watch the death animation and the fade back to the hideout.
    // Use an isolated QA profile (Tools > Gameplay > NPC Rewards), because death removes unsecured items from the save.
    [MenuItem("Tools/Gameplay/Player Shooting/Play Probe - Kill Player")]
    public static void Kill()
    {
        var health = Object.FindAnyObjectByType<RaidHealth>();
        if (!EditorApplication.isPlaying || !health) throw new InvalidOperationException("Enter play mode first");
        if (!SessionState.GetString("InventorySave.TestPath", "").Contains(".utmp")) throw new InvalidOperationException("Use a QA profile first");
        Application.runInBackground = true;
        health.Damage(100000);
        var animator = health.GetComponentInChildren<Animator>();
        Debug.Log($"PLAYER_DEATH_PROBE: health {health.health}, Dead {animator.GetBool("Dead")}");
    }
}

public static class EntrySupplyProbe
{
    [MenuItem("Tools/Gameplay/Player Shooting/Play Probe - Entry Supply Contents")]
    public static void Report()
    {
        var route = Object.FindAnyObjectByType<RaidRouteDirector>();
        if (!EditorApplication.isPlaying || !route || !route.EntrySupply) throw new InvalidOperationException("Enter the raid in play mode first");
        Debug.Log("ENTRY_SUPPLY: " + string.Join(", ", route.EntrySupply.Contents.Stacks.Select(s => s.item.itemId + " x" + s.quantity)));
    }
}

public static class SceneTravelProbe
{
    static void Teleport(Vector3 position)
    {
        var player = Object.FindAnyObjectByType<TopDownPlayer>();
        if (!EditorApplication.isPlaying || !player) throw new InvalidOperationException("Enter play mode first");
        Application.runInBackground = true;
        var controller = player.GetComponent<CharacterController>();
        controller.enabled = false; player.transform.position = position; controller.enabled = true;
        Physics.SyncTransforms();
    }

    // Hideout: puts the player inside the portal trigger.
    [MenuItem("Tools/Gameplay/Player Shooting/Play Probe - Walk Into Portal")]
    public static void Portal()
    {
        var portal = Object.FindAnyObjectByType<ScenePortal>();
        if (!portal) throw new InvalidOperationException("No portal in this scene");
        Teleport(portal.GetComponent<BoxCollider>().bounds.center);
    }

    // Raid: puts the player on the first open exit; extraction takes its countdown, then fades out.
    [MenuItem("Tools/Gameplay/Player Shooting/Play Probe - Stand On Exit")]
    public static void Exit()
    {
        var route = Object.FindAnyObjectByType<RaidRouteDirector>();
        if (!route) throw new InvalidOperationException("No raid route in this scene");
        Teleport(route.Points[route.ExitIndices[0]].transform.position + Vector3.up * .2f);
    }
}
