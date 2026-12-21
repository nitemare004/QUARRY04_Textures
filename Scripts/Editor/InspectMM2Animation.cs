
using UnityEngine;
using UnityEditor;
using System.IO;

public class InspectMM2Animation {
    private const string RiderPath = "BikeAndRider/Rider02";
    private const string OutputFolder = "Assets/GeneratedAnimations";

    [MenuItem("Tools/MM2/Inspect Selected Animation")]
    private static void InspectSelectedAnimation() {
        AnimationClip clip = Selection.activeObject as AnimationClip;

        if (clip == null) {
            Debug.LogError("Select an AnimationClip first.");
            return;
        }

        int riderCount = 0;
        int otherCount = 0;

        foreach (EditorCurveBinding binding in
                 AnimationUtility.GetCurveBindings(clip)) {
            if (IsRiderPath(binding.path))
                riderCount++;
            else
                otherCount++;
        }

        Debug.Log(
            $"Animation: {clip.name}\n" +
            $"Rider curves: {riderCount}\n" +
            $"Other curves: {otherCount}"
        );
    }

    [MenuItem("Tools/MM2/Create Rider-Only Copy")]
    private static void CreateRiderOnlyCopy() {
        AnimationClip source = Selection.activeObject as AnimationClip;

        if (source == null) {
            Debug.LogError("Select an AnimationClip in the Project window first.");
            return;
        }

        AnimationClip copy = new AnimationClip {
            name = source.name + "_RiderOnly",
            frameRate = source.frameRate,
            legacy = source.legacy,
            wrapMode = source.wrapMode
        };

        // Preserve the original clip settings.
        AnimationUtility.SetAnimationClipSettings(
            copy,
            AnimationUtility.GetAnimationClipSettings(source)
        );

        int copiedCurves = 0;
        int skippedCurves = 0;

        // Copy only rider transform/property curves.
        foreach (EditorCurveBinding binding in
                 AnimationUtility.GetCurveBindings(source)) {
            if (IsRiderPath(binding.path)) {
                AnimationCurve curve =
                    AnimationUtility.GetEditorCurve(source, binding);

                if (curve != null) {
                    AnimationUtility.SetEditorCurve(
                        copy,
                        binding,
                        curve
                    );

                    copiedCurves++;
                }
            } else {
                skippedCurves++;
            }
        }

        // Preserve rider object-reference curves, if any.
        foreach (EditorCurveBinding binding in
                 AnimationUtility.GetObjectReferenceCurveBindings(source)) {
            if (IsRiderPath(binding.path)) {
                ObjectReferenceKeyframe[] keys =
                    AnimationUtility.GetObjectReferenceCurve(source, binding);

                AnimationUtility.SetObjectReferenceCurve(
                    copy,
                    binding,
                    keys
                );
            }
        }

        // Preserve animation events.
        AnimationUtility.SetAnimationEvents(
            copy,
            AnimationUtility.GetAnimationEvents(source)
        );

        if (!AssetDatabase.IsValidFolder(OutputFolder)) {
            AssetDatabase.CreateFolder(
                "Assets",
                "GeneratedAnimations"
            );
        }

        string assetPath = AssetDatabase.GenerateUniqueAssetPath(
            OutputFolder + "/" + source.name + "_RiderOnly.anim"
        );

        AssetDatabase.CreateAsset(copy, assetPath);
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        Selection.activeObject = copy;
        EditorGUIUtility.PingObject(copy);

        Debug.Log(
            $"Created rider-only animation: {assetPath}\n" +
            $"Copied curves: {copiedCurves}\n" +
            $"Skipped motorcycle/other curves: {skippedCurves}"
        );
    }

    private static bool IsRiderPath(string path) {
        return path == RiderPath ||
               path.StartsWith(RiderPath + "/");
    }
}
