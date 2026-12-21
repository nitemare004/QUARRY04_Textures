
using UnityEngine;

[DefaultExecutionOrder(100)]
public class BikeCameraFollow : MonoBehaviour {
    [Header("Target")]
    public Transform target;

    [Header("Camera Position")]
    public float distance = 6f;
    public float height = 2.5f;
    public float lookAtHeight = 1.0f;

    [Header("Camera Angle")]
    public float sideViewAngle = 15f;
    public float cameraTurnSpeed = 100f;

    [Header("Smoothing")]
    public float positionSmoothTime = 0.15f;
    public float rotationSharpness = 8f;

    private Vector3 positionVelocity;
    private Vector3 cameraForward = Vector3.forward;

    private Vector3 GetTargetFlatForward() {
        Vector3 forward = Vector3.ProjectOnPlane(
            target.forward,
            Vector3.up
        );

        if (forward.sqrMagnitude > 0.001f)
            return forward.normalized;

        return cameraForward;
    }

    private Vector3 GetDesiredPosition() {
        // Offset the camera sideways from the bike's direction.
        Vector3 offsetForward =
            Quaternion.AngleAxis(
                sideViewAngle,
                Vector3.up
            ) * cameraForward;

        return target.position
            - offsetForward * distance
            + Vector3.up * height;
    }

    private void Start() {
        if (target == null)
            return;

        cameraForward = GetTargetFlatForward();

        transform.position = GetDesiredPosition();

        Vector3 lookPoint =
            target.position + Vector3.up * lookAtHeight;

        transform.rotation = Quaternion.LookRotation(
            lookPoint - transform.position,
            Vector3.up
        );
    }

    private void LateUpdate() {
        if (target == null)
            return;

        // Gradually rotate the camera toward the bike's direction.
        Vector3 targetForward = GetTargetFlatForward();

        cameraForward = Vector3.RotateTowards(
            cameraForward,
            targetForward,
            cameraTurnSpeed * Mathf.Deg2Rad * Time.deltaTime,
            0f
        ).normalized;

        // Smoothly follow the motorcycle.
        Vector3 desiredPosition = GetDesiredPosition();

        transform.position = Vector3.SmoothDamp(
            transform.position,
            desiredPosition,
            ref positionVelocity,
            positionSmoothTime
        );

        // Keep looking toward the rider.
        Vector3 lookPoint =
            target.position + Vector3.up * lookAtHeight;

        Vector3 lookDirection =
            lookPoint - transform.position;

        if (lookDirection.sqrMagnitude > 0.001f) {
            Quaternion desiredRotation =
                Quaternion.LookRotation(
                    lookDirection,
                    Vector3.up
                );

            float rotationBlend =
                1f - Mathf.Exp(
                    -rotationSharpness * Time.deltaTime
                );

            transform.rotation = Quaternion.Slerp(
                transform.rotation,
                desiredRotation,
                rotationBlend
            );
        }
    }
}
