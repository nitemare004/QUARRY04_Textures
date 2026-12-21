using UnityEngine;

public class ModelBoundsReport : MonoBehaviour {
    public Transform trackRoot;
    public Transform bikeRoot;

    void Start() {
        ReportBounds("TRACK", trackRoot);
        ReportBounds("MOTORCYCLE", bikeRoot);
    }

    void ReportBounds(string label, Transform root) {
        if (root == null) {
            Debug.LogError(label + ": Missing reference.");
            return;
        }

        Debug.Log(
            label + " ROOT: " + root.name +
            " | Parent: " + (root.parent != null
                ? root.parent.name : "None") +
            " | World Position: " + root.position +
            " | Local Scale: " + root.localScale +
            " | Lossy Scale: " + root.lossyScale
        );

        Renderer[] renderers =
            root.GetComponentsInChildren<Renderer>(true);

        bool found = false;
        Bounds bounds = new Bounds();

        foreach (Renderer r in renderers) {
            if (!(r is MeshRenderer) &&
                !(r is SkinnedMeshRenderer))
                continue;

            if (!found) {
                bounds = r.bounds;
                found = true;

                Debug.Log(
                    label + " FIRST MESH: " + r.name +
                    " | Parent: " + r.transform.parent.name +
                    " | World Bounds: " + r.bounds.size
                );
            } else {
                bounds.Encapsulate(r.bounds);
            }
        }

        if (!found) {
            Debug.LogError(label + ": No renderers found.");
            return;
        }

        Debug.Log(
            label + " FINAL BOUNDS | Center: " +
            bounds.center +
            " | Dimensions: " + bounds.size +
            " | Renderers: " + renderers.Length
        );
    }
}