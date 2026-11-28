using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

/// <summary>
/// Retargets the KayKit PrototypePete animation clips (Idle, Run, Attack) onto
/// the character_dog model and creates a DogCharacter.controller that uses them.
///
/// v2 - rest-pose rebasing. Pete's clips store ABSOLUTE local positions/rotations
/// for each part (Body sits ~1m above origin, arms at Pete-specific coordinates).
/// Applying them raw teleported the dog's arms off their sockets and lifted the
/// whole dog (the "lost arms / levitating" bug). This version instead:
///   - keeps only the MOTION of each curve, rebased onto the dog's authored rest
///     pose (position: dog rest + (pete value - pete value at t=0);
///      rotation: offset * pete rotation, where offset maps pete's first key
///     onto the dog's rest rotation),
///   - drops scale and handSlot curves.
///
/// v3 - also drops the Body->root ROTATION curves. When the Animator and the
/// Rigidbody sit on the same GameObject (the dog used directly as the player),
/// the animation pass overwrites the transform's localRotation every frame and
/// cancels rb.MoveRotation - the character moved but never turned ("unable to
/// rotate" bug). Only Head / armLeft / armRight are animated now; the dog root
/// itself is never touched by the clips.
///
/// v4 - rotation-only. Position curves for head/arms are dropped too: any
/// written localPosition value (even rest-rebased) can move parts off their
/// sockets and lift the mesh - the "levitating dog" persisted while any
/// position curve existed. Rotations pivot each node around its own socket,
/// so the swings stay visible and nothing can drift or float.
///
/// Run via: Tools > KayKit > Retarget Clips For Dog
/// Safe to re-run - it overwrites Assets/Animations/Dog/*.
/// </summary>
public static class KayKitDogRetarget
{
    private const string DogModelPath = "Assets/Resources/KayKitAnimations/character_dog.fbx";
    private const string PeteAttackClipPath = "Assets/Resources/KayKitAnimations/KayKit Animated Character_Attack(1h).anim";
    private const string OutputFolder = "Assets/Animations/Dog";
    private const string PeteRoot = "KayKit Animated Character";

    private struct NodeTarget
    {
        public string Path;         // path relative to the dog's root; "" is the root itself
        public Quaternion RestRot; // the node's authored rest rotation (from the FBX)
    }

    private struct CurveEntry
    {
        public EditorCurveBinding Binding;
        public AnimationCurve Curve;
    }

    private struct CurveGroup
    {
        public NodeTarget Target;                    // dog node these curves belong to
        public Dictionary<string, CurveEntry> Comps; // ".x"/".y"/".z"/".w" component curves
    }

    private static NodeTarget headTarget, armLeftTarget, armRightTarget;

    [MenuItem("Tools/KayKit/Retarget Clips For Dog")]
    public static void Retarget()
    {
        // The dog was previously set to copy Pete's avatar, which silently fails
        // (different node names). Its own avatar is what makes path binding work.
        ModelImporter importer = AssetImporter.GetAtPath(DogModelPath) as ModelImporter;
        if (importer != null && importer.avatarSetup == ModelImporterAvatarSetup.CopyFromOther)
        {
            Debug.Log("[KayKitDogRetarget] Dog rig was 'Copy From Other Avatar' - switching to 'Create From This Model' and reimporting.");
            importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            importer.SaveAndReimport();
        }

        GameObject dog = AssetDatabase.LoadAssetAtPath<GameObject>(DogModelPath);
        if (dog == null)
        {
            Debug.LogError("[KayKitDogRetarget] Dog model not found at " + DogModelPath);
            return;
        }

        Transform root = dog.transform;

        // Dump the dog's hierarchy so the mapping is verifiable in the Console.
        StringBuilder dump = new StringBuilder("[KayKitDogRetarget] Dog hierarchy under '" + root.name + "':\n");
        foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
        {
            if (t == root) continue;
            dump.AppendLine("  " + AnimationUtility.CalculateTransformPath(t, root));
        }
        Debug.Log(dump.ToString());

        Transform headT = FindNode(dog, "head");
        Transform armLeftT = FindNode(dog, "armleft");
        Transform armRightT = FindNode(dog, "armright");
        if (headT == null || armLeftT == null || armRightT == null)
        {
            Debug.LogError("[KayKitDogRetarget] Could not find Head/ArmLeft/ArmRight nodes on the dog model. See the hierarchy dump above.");
            return;
        }

        headTarget = MakeTarget(headT, root);
        armLeftTarget = MakeTarget(armLeftT, root);
        armRightTarget = MakeTarget(armRightT, root);
        // NOTE: Pete's "Body" node is intentionally NOT mapped onto the dog root.
        // Animating the dog root's localRotation makes the animation pass cancel
        // rb.MoveRotation every frame when the Animator and Rigidbody share the
        // same GameObject - the character moves but never turns.

        Debug.Log("[KayKitDogRetarget] Rotation-only retarget. Head: '" + headTarget.Path + "', armLeft: '" + armLeftTarget.Path + "', armRight: '" + armRightTarget.Path + "'. No position curves are written at all - parts stay exactly on their sockets.");

        AnimationClip peteIdle = LoadClipFromFbx("Assets/Resources/KayKitAnimations/Idle.fbx", "Idle");
        AnimationClip peteRun = LoadClipFromFbx("Assets/Resources/KayKitAnimations/Run.fbx", "Run");
        AnimationClip peteWalk = LoadClipFromFbx("Assets/Resources/KayKitAnimations/Walk.fbx", "Walk");
        AnimationClip peteAttack = AssetDatabase.LoadAssetAtPath<AnimationClip>(PeteAttackClipPath);
        if (peteIdle == null || peteRun == null || peteWalk == null || peteAttack == null)
        {
            Debug.LogError("[KayKitDogRetarget] Could not load the source Pete clips.");
            return;
        }

        EnsureFolder();

        string summary;
        AnimationClip dogIdle = RetargetClip(peteIdle, "DogIdle", out summary);
        Debug.Log("[KayKitDogRetarget] DogIdle: " + summary);
        AnimationClip dogRun = RetargetClip(peteRun, "DogRun", out summary);
        Debug.Log("[KayKitDogRetarget] DogRun: " + summary);
        AnimationClip dogWalk = RetargetClip(peteWalk, "DogWalk", out summary);
        Debug.Log("[KayKitDogRetarget] DogWalk: " + summary);
        AnimationClip dogAttack = RetargetClip(peteAttack, "DogAttack1h", out summary);
        Debug.Log("[KayKitDogRetarget] DogAttack1h: " + summary);

        SaveClip(dogIdle, OutputFolder + "/DogIdle.anim");
        SaveClip(dogRun, OutputFolder + "/DogRun.anim");
        SaveClip(dogWalk, OutputFolder + "/DogWalk.anim");
        SaveClip(dogAttack, OutputFolder + "/DogAttack1h.anim");

        // Build (or rebuild) DogCharacter.controller in place - same asset GUID,
        // so Animators already pointing at DogCharacter.controller stay wired.
        // Sprint wiring: Idle <-> Walk on isMoving, Walk <-> Run on isSprinting.
        string controllerPath = OutputFolder + "/DogCharacter.controller";
        AnimatorController controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(controllerPath);
        if (controller == null)
        {
            controller = AnimatorController.CreateAnimatorControllerAtPath(controllerPath);
        }

        // Wipe parameters, states and transitions for a clean rebuild.
        controller.parameters = new AnimatorControllerParameter[0];
        foreach (AnimatorControllerLayer layer in controller.layers)
        {
            AnimatorStateMachine machine = layer.stateMachine;
            machine.anyStateTransitions = new AnimatorStateTransition[0];
            machine.entryTransitions = new AnimatorTransition[0];
            ChildAnimatorState[] oldStates = machine.states;
            machine.states = new ChildAnimatorState[0];
            machine.defaultState = null;
            foreach (ChildAnimatorState old in oldStates)
            {
                if (old.state != null) Object.DestroyImmediate(old.state, true);
            }
        }

        controller.AddParameter("isMoving", AnimatorControllerParameterType.Bool);
        controller.AddParameter("isSprinting", AnimatorControllerParameterType.Bool);
        controller.AddParameter("Take", AnimatorControllerParameterType.Trigger);

        AnimatorStateMachine sm = controller.layers[0].stateMachine;
        AnimatorState idleState = sm.AddState("Idle");
        AnimatorState walkState = sm.AddState("Walk");
        AnimatorState runState = sm.AddState("Run");
        AnimatorState attackState = sm.AddState("Attack");
        idleState.motion = dogIdle;
        walkState.motion = dogWalk;
        runState.motion = dogRun;
        attackState.motion = dogAttack;
        sm.defaultState = idleState;

        // Sprinting straight from standing still (isMoving + isSprinting both
        // become true the same frame) - listed first so it wins over Idle->Walk.
        AnimatorStateTransition idleToRun = Wire(idleState, runState);
        idleToRun.AddCondition(AnimatorConditionMode.If, 0f, "isMoving");
        idleToRun.AddCondition(AnimatorConditionMode.If, 0f, "isSprinting");

        // Regular movement.
        Wire(idleState, walkState).AddCondition(AnimatorConditionMode.If, 0f, "isMoving");
        Wire(walkState, idleState).AddCondition(AnimatorConditionMode.IfNot, 0f, "isMoving");

        // Sprint toggle while walking.
        Wire(walkState, runState).AddCondition(AnimatorConditionMode.If, 0f, "isSprinting");
        Wire(runState, walkState).AddCondition(AnimatorConditionMode.IfNot, 0f, "isSprinting");

        // Stopping while still holding shift.
        Wire(runState, idleState).AddCondition(AnimatorConditionMode.IfNot, 0f, "isMoving");

        // Attack: from any state on the Take trigger, returns to idle afterwards.
        AnimatorStateTransition anyToAttack = sm.AddAnyStateTransition(attackState);
        anyToAttack.AddCondition(AnimatorConditionMode.If, 0f, "Take");
        anyToAttack.canTransitionToSelf = false;
        AnimatorStateTransition attackToIdle = attackState.AddTransition(idleState);
        attackToIdle.hasExitTime = true;
        attackToIdle.exitTime = 0.7f;
        attackToIdle.duration = 0.25f;

        EditorUtility.SetDirty(controller);
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        Debug.Log("[KayKitDogRetarget] Done. DogIdle/DogWalk/DogRun/DogAttack1h.anim and DogCharacter.controller (Idle/Walk/Run/Attack with sprint wiring) written to " + OutputFolder + ". Hold Left Shift while moving to sprint. The controller asset is rebuilt in place, so Animator references survive re-runs.");
    }

    // ---------------------------------------------------------------- curve retargeting

    private static AnimationClip RetargetClip(AnimationClip source, string newName, out string summary)
    {
        AnimationClip copy = Object.Instantiate(source);
        copy.name = newName;

        foreach (EditorCurveBinding b in AnimationUtility.GetCurveBindings(copy))
        {
            AnimationUtility.SetEditorCurve(copy, b, null);
        }

        // Group source curves by (mapped path, base property); each group holds
        // the per-component curves (".x", ".y", ".z", ".w") plus its target node.
        Dictionary<string, CurveGroup> groups = new Dictionary<string, CurveGroup>();
        HashSet<string> seenBaseProps = new HashSet<string>();

        foreach (EditorCurveBinding b in AnimationUtility.GetCurveBindings(source))
        {
            if (!TryGetTarget(b.path, out NodeTarget target)) continue; // root / Body / handSlots / unknown: dropped

            string prop = b.propertyName;
            string suffix = null;
            if (prop.EndsWith(".x")) suffix = ".x";
            else if (prop.EndsWith(".y")) suffix = ".y";
            else if (prop.EndsWith(".z")) suffix = ".z";
            else if (prop.EndsWith(".w")) suffix = ".w";
            if (suffix == null) continue; // non-component curve: dropped

            AnimationCurve curve = AnimationUtility.GetEditorCurve(source, b);
            if (curve == null || curve.keys.Length == 0) continue;

            string baseProp = prop.Substring(0, prop.Length - 2);
            seenBaseProps.Add(baseProp);

            string groupKey = target.Path + "#" + baseProp;
            CurveGroup group;
            if (!groups.TryGetValue(groupKey, out group))
            {
                group = new CurveGroup { Target = target, Comps = new Dictionary<string, CurveEntry>() };
                groups[groupKey] = group;
            }
            group.Comps[suffix] = new CurveEntry { Binding = b, Curve = curve };
        }

        int rotGroups = 0, droppedPosGroups = 0;
        StringBuilder notes = new StringBuilder();
        StringBuilder written = new StringBuilder();

        foreach (KeyValuePair<string, CurveGroup> kv in groups)
        {
            string mappedPath = kv.Value.Target.Path;
            string baseProp = kv.Key.Substring(kv.Key.IndexOf('#') + 1);
            NodeTarget target = kv.Value.Target;
            bool write = false;

            if (baseProp == "m_LocalPosition")
            {
                // v4: positions are dropped entirely. Writing any localPosition
                // moves parts off their authored sockets and lifts the mesh
                // (the "levitating dog" bug). Rotations pivot around the socket
                // instead, which is what makes the swing visible anyway.
                droppedPosGroups++;
            }
            else if (baseProp == "m_LocalRotation")
            {
                if (RebaseQuaternionCurves(kv.Value.Comps, target.RestRot)) { rotGroups++; write = true; }
                else notes.AppendLine("  (rotation group left unchanged - key mismatch: " + kv.Key + ")");
            }
            else if (baseProp == "localEulerAnglesRaw")
            {
                if (RebaseEulerCurves(kv.Value.Comps, target.RestRot)) { rotGroups++; write = true; }
                else notes.AppendLine("  (rotation group left unchanged - key mismatch: " + kv.Key + ")");
            }
            // everything else (scale, material floats) is dropped

            if (!write) continue;

            foreach (KeyValuePair<string, CurveEntry> e in kv.Value.Comps)
            {
                EditorCurveBinding nb = e.Value.Binding;
                nb.path = mappedPath;
                AnimationUtility.SetEditorCurve(copy, nb, e.Value.Curve);
                written.Append("\n    " + mappedPath + " " + nb.propertyName + " (" + e.Value.Curve.keys.Length + " keys)");
            }
        }

        summary = rotGroups + " rotation group(s) written, " + droppedPosGroups
            + " position group(s) dropped (rotation-only retarget); curve properties: "
            + string.Join(", ", new List<string>(seenBaseProps).ToArray())
            + "; bindings written:" + written.ToString();
        if (notes.Length > 0) summary += "\n" + notes.ToString();
        return copy;
    }

    /// <summary>Rotates all quaternion keys so key 0 lands exactly on the dog's
    /// rest rotation; Pete's swing is applied relative to that.</summary>
    private static bool RebaseQuaternionCurves(Dictionary<string, CurveEntry> comps, Quaternion restRot)
    {
        if (!comps.ContainsKey(".x") || !comps.ContainsKey(".y") || !comps.ContainsKey(".z") || !comps.ContainsKey(".w")) return false;

        AnimationCurve cx = comps[".x"].Curve, cy = comps[".y"].Curve, cz = comps[".z"].Curve, cw = comps[".w"].Curve;
        int n = cx.keys.Length;
        if (n == 0 || cy.keys.Length != n || cz.keys.Length != n || cw.keys.Length != n) return false;

        Quaternion q0 = new Quaternion(cx.keys[0].value, cy.keys[0].value, cz.keys[0].value, cw.keys[0].value);
        Quaternion offset = restRot * Quaternion.Inverse(q0);

        Keyframe[] kx = new Keyframe[n], ky = new Keyframe[n], kz = new Keyframe[n], kw = new Keyframe[n];
        for (int i = 0; i < n; i++)
        {
            Quaternion q = new Quaternion(cx.keys[i].value, cy.keys[i].value, cz.keys[i].value, cw.keys[i].value);
            Quaternion qn = offset * q;
            kx[i] = CloneKey(cx.keys[i], qn.x);
            ky[i] = CloneKey(cy.keys[i], qn.y);
            kz[i] = CloneKey(cz.keys[i], qn.z);
            kw[i] = CloneKey(cw.keys[i], qn.w);
        }
        cx.keys = kx; cy.keys = ky; cz.keys = kz; cw.keys = kw;
        return true;
    }

    /// <summary>Same rebasing for euler-curves clips (rotation stored as
    /// localEulerAnglesRaw instead of m_LocalRotation).</summary>
    private static bool RebaseEulerCurves(Dictionary<string, CurveEntry> comps, Quaternion restRot)
    {
        if (!comps.ContainsKey(".x") || !comps.ContainsKey(".y") || !comps.ContainsKey(".z")) return false;

        AnimationCurve cx = comps[".x"].Curve, cy = comps[".y"].Curve, cz = comps[".z"].Curve;
        int n = cx.keys.Length;
        if (n == 0 || cy.keys.Length != n || cz.keys.Length != n) return false;

        Quaternion q0 = Quaternion.Euler(cx.keys[0].value, cy.keys[0].value, cz.keys[0].value);
        Quaternion offset = restRot * Quaternion.Inverse(q0);

        Keyframe[] kx = new Keyframe[n], ky = new Keyframe[n], kz = new Keyframe[n];
        for (int i = 0; i < n; i++)
        {
            Quaternion q = Quaternion.Euler(cx.keys[i].value, cy.keys[i].value, cz.keys[i].value);
            Vector3 e = (offset * q).eulerAngles;
            kx[i] = CloneKey(cx.keys[i], e.x);
            ky[i] = CloneKey(cy.keys[i], e.y);
            kz[i] = CloneKey(cz.keys[i], e.z);
        }
        cx.keys = kx; cy.keys = ky; cz.keys = kz;
        return true;
    }

    private static Keyframe CloneKey(Keyframe k, float value)
    {
        // Struct copy keeps time, tangents/slopes, weights and weighted mode
        // (their property names differ between Unity versions, so we never
        // touch them directly) - we only replace the value.
        Keyframe nk = k;
        nk.value = value;
        return nk;
    }

    /// <summary>Creates a no-exit-time transition between two animator states.</summary>
    private static AnimatorStateTransition Wire(AnimatorState from, AnimatorState to)
    {
        AnimatorStateTransition t = from.AddTransition(to);
        t.hasExitTime = false;
        t.duration = 0.15f;
        return t;
    }

    // ---------------------------------------------------------------- mapping helpers

    private static NodeTarget MakeTarget(Transform node, Transform root)
    {
        NodeTarget t = new NodeTarget();
        t.Path = AnimationUtility.CalculateTransformPath(node, root);
        t.RestRot = node.localRotation;
        return t;
    }

    private static bool TryGetTarget(string petePath, out NodeTarget target)
    {
        switch (petePath)
        {
            case PeteRoot + "/Body/Head": target = headTarget; return true;
            case PeteRoot + "/Body/armLeft": target = armLeftTarget; return true;
            case PeteRoot + "/Body/armRight": target = armRightTarget; return true;
            // Pete's "Body" is deliberately NOT mapped (see v3 note above):
            // animating the dog root's rotation cancels rb.MoveRotation.
            default: target = default(NodeTarget); return false;      // root / Body / handSlots: dropped
        }
    }

    private static Transform FindNode(GameObject dog, string namePart)
    {
        foreach (Transform t in dog.GetComponentsInChildren<Transform>(true))
        {
            if (t == dog.transform) continue;
            if (t.name.ToLowerInvariant().Contains(namePart))
            {
                if (t.GetComponentsInChildren<Renderer>(true).Length == 0)
                {
                    Debug.LogWarning("[KayKitDogRetarget] Node '" + t.name + "' (matched '" + namePart + "') has no renderers underneath - animating it won't be visible. Check the hierarchy dump.", t);
                }
                return t;
            }
        }
        Debug.LogError("[KayKitDogRetarget] No node containing '" + namePart + "' found on the dog model.");
        return null;
    }

    // ---------------------------------------------------------------- asset helpers

    private static AnimationClip LoadClipFromFbx(string fbxPath, string clipName)
    {
        foreach (Object asset in AssetDatabase.LoadAllAssetsAtPath(fbxPath))
        {
            AnimationClip clip = asset as AnimationClip;
            if (clip != null && clip.name.EndsWith("|" + clipName))
            {
                return clip;
            }
        }
        Debug.LogError("[KayKitDogRetarget] Clip '" + clipName + "' not found in " + fbxPath);
        return null;
    }

    private static void SaveClip(AnimationClip clip, string path)
    {
        DeleteIfExists(path);
        AssetDatabase.CreateAsset(clip, path);
    }

    private static void DeleteIfExists(string path)
    {
        if (AssetDatabase.LoadAssetAtPath<Object>(path) != null)
        {
            AssetDatabase.DeleteAsset(path);
        }
    }

    private static void EnsureFolder()
    {
        if (!AssetDatabase.IsValidFolder("Assets/Animations")) AssetDatabase.CreateFolder("Assets", "Animations");
        if (!AssetDatabase.IsValidFolder(OutputFolder)) AssetDatabase.CreateFolder("Assets/Animations", "Dog");
    }
}
