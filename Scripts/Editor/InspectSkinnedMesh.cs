
using UnityEngine;
using UnityEditor;
using System.Text;

public class InspectSkinnedMesh {
    [MenuItem("Tools/MM2/Inspect Selected Skinned Mesh")]
    private static void InspectSelectedMesh() {
        GameObject selected = Selection.activeGameObject;

        if (selected == null) {
            Debug.LogError("Select a GameObject first.");
            return;
        }

        SkinnedMeshRenderer renderer =
            selected.GetComponent<SkinnedMeshRenderer>();

        if (renderer == null) {
            Debug.LogError("Selected object has no SkinnedMeshRenderer.");
            return;
        }

        StringBuilder output = new StringBuilder();

        output.AppendLine("SKINNED MESH: " + selected.name);
        output.AppendLine(
            "Mesh: " +
            (renderer.sharedMesh != null
                ? renderer.sharedMesh.name
                : "None")
        );

        output.AppendLine(
            "Root Bone: " +
            (renderer.rootBone != null
                ? renderer.rootBone.name
                : "None")
        );

        Transform[] bones = renderer.bones;

        output.AppendLine("TOTAL BONES: " + bones.Length);
        output.AppendLine("BONE LIST:");

        for (int i = 0; i < bones.Length; i++) {
            Transform bone = bones[i];

            output.AppendLine(
                i + ": " +
                (bone != null
                    ? bone.name
                    : "NULL")
            );
        }

        Debug.Log(output.ToString(), selected);
    }
}
