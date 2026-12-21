using System;
using System.IO;
using System.Runtime.InteropServices;
using UnityEngine;

public class MM2Bike : MonoBehaviour {
    private const string DLL = "mm2_unity_bridge";
    [Header("Track Environment")]
    public string environmentFileName = "QUARRY04.ENV";
    private IntPtr bikeHandle = IntPtr.Zero;

    [Header("Rider Animation")]
    public Animator riderAnimator;

    private static readonly int IsMovingHash =
        Animator.StringToHash("IsMoving");

    [Header("Rider Seat Position")]
    public Transform riderRoot;

    public Vector3 stationaryPelvisOffset =
    new Vector3(0.5f, 0.2f, -0.09f);

    public Vector3 movingPelvisOffset =
        new Vector3(0f, 0.2f, -0.09f);

    public float riderMoveStartSpeed = 2.0f;
    public float riderMoveStopSpeed = 1.0f;
    public float seatTransitionSmoothTime = 0.4f;

    private bool riderIsMoving;
    private float riderPostureBlend;
    private float riderPostureBlendVelocity;

    [Header("Rider Body Position")]
    public Transform riderLeanSource;
    private Quaternion originalRiderLeanSourceRotation;
    public Transform riderLowerTorso;

    public float maxRiderPitchDegrees = 12f;
    public float riderBodySmoothTime = 0.15f;

    private float currentLeanInput;
    private float visualRiderPitch;
    private float visualRiderPitchVelocity;
    public Transform riderPelvisSceneTarget;

    [Header("Foot IK Target References")]
    public Transform leftPegSource;
    public Transform rightPegSource;
    public Transform leftGroundSource;

    public Transform leftFootSceneTarget;
    public Transform rightFootSceneTarget;

    [Header("Foot Ankle Offsets - Bike Local Units")]
    public Vector3 stationaryLeftAnkleOffset =
    new Vector3(0.45f, 0.50f, 0.29f);

    public Vector3 movingLeftAnkleOffset =
        new Vector3(0.017f, 0.357f, -0.184f);

    public Vector3 movingRightAnkleOffset =
        new Vector3(-0.017f, 0.357f, -0.184f);

    [Header("Hand IK Targets")]
    public Transform leftGripSource;
    public Transform leftGripSceneTarget;
    public Transform rightGripSource;
    public Transform rightGripSceneTarget;

    [Header("Visual Model")]
    public Transform visualRoot;

    [Header("Suspension Visuals")]
    public Transform handlebarsFrame;
    public Transform frontShocksFrame;
    public Transform rearSwingArmFrame;

    private float[] wheelRates = new float[4];

    private float frontWheelRate;
    private float rearWheelRate;

    private float previousFrontWheelAngle;
    private float currentFrontWheelAngle;

    private float previousRearWheelAngle;
    private float currentRearWheelAngle;

    private float currentSteerShare;

    private float visualSteerShare;
    private float visualSteerVelocity;

    [Header("Handlebar Smoothing")]
    public float handlebarSmoothTime = 0.15f;

    private Quaternion originalHandlebarsLocalRotation;
    private Vector3 steeringAxisInParent = Vector3.up;

    private const float STEER_LOCK_DEGREES = 40f;

    private Quaternion originalFrontWheelLocalRotation;
    private Quaternion originalRearWheelLocalRotation;

    [Header("Wheel Visuals")]
    public Transform frontWheelVisual;
    public Transform rearWheelVisual;
    private Vector3 originalFrontShocksLocalPosition;
    private Quaternion originalRearSwingArmLocalRotation;

    private float[] transformMatrix = new float[16];

    // Physics interpolation
    private Vector3 previousPhysicsPosition;
    private Vector3 currentPhysicsPosition;

    private Quaternion previousPhysicsRotation;
    private Quaternion currentPhysicsRotation;

    private bool hasPhysicsPose = false;
    private float[] suspensionFrames = new float[4];

    private const float FEET_TO_METERS = 0.3048f;

    [DllImport(DLL, CallingConvention = CallingConvention.Cdecl)]
    private static extern float mm2_get_bars_share(IntPtr bike);
    [DllImport(DLL, CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr mm2_create_bike_with_terrain(
    [In] byte[] terrainBytes,
    UIntPtr terrainLen,
    float originX,
    float originZ
);

    [DllImport(DLL, CallingConvention = CallingConvention.Cdecl)]
    private static extern int mm2_get_env_scene_info(
    [In] byte[] envBytes,
    UIntPtr envLen,
    IntPtr envFilename,
    [Out] float[] output
);

    [DllImport(DLL, CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr mm2_create_bike_with_env(
    [In] byte[] envBytes,
    UIntPtr envLen,
    IntPtr envFilename,
    float originX,
    float originZ
);

    [DllImport(DLL, CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr mm2_create_bike();

    [DllImport(DLL, CallingConvention = CallingConvention.Cdecl)]
    private static extern void mm2_destroy_bike(IntPtr bike);

    [DllImport(DLL, CallingConvention = CallingConvention.Cdecl)]
    private static extern void mm2_step(
        IntPtr bike,
        float throttle,
        float brake,
        float steer,
        float lean,
        float deltaTime
    );

    [DllImport(DLL, CallingConvention = CallingConvention.Cdecl)]
    private static extern float mm2_get_speed(IntPtr bike);

    [DllImport(DLL, CallingConvention = CallingConvention.Cdecl)]
    private static extern void mm2_get_transform(
        IntPtr bike,
        [Out] float[] matrix
    );

    [DllImport(DLL, CallingConvention = CallingConvention.Cdecl)]
    private static extern void mm2_get_suspension_frames(
    IntPtr bike,
    [Out] float[] output
);

    [DllImport(DLL, CallingConvention = CallingConvention.Cdecl)]
    private static extern void mm2_get_wheel_rates(
    IntPtr bike,
    [Out] float[] output
);

    private void Start() {
        string envPath = Path.Combine(
    Application.streamingAssetsPath,
    "Tracks",
    environmentFileName
);

        IntPtr envFilenamePointer = IntPtr.Zero;

        try {
            if (!File.Exists(envPath)) {
                Debug.LogError("ENV FILE NOT FOUND: " + envPath);
                return;
            }

            byte[] envBytes = File.ReadAllBytes(envPath);

            string envFilename = Path.GetFileName(envPath);

            envFilenamePointer =
                Marshal.StringToHGlobalAnsi(envFilename);

            Debug.Log(
                "Loading MCM2 ENV | File: " + envFilename +
                " | Size: " + envBytes.Length + " bytes"
            );

            bikeHandle = mm2_create_bike_with_env(
                envBytes,
                new UIntPtr((uint)envBytes.Length),
                envFilenamePointer,
                3469.07813f,
                3864.79688f
            );

            float[] sceneInfo = new float[6];

            int sceneInfoResult = mm2_get_env_scene_info(
                envBytes,
                new UIntPtr((uint)envBytes.Length),
                envFilenamePointer,
                sceneInfo
            );

            if (sceneInfoResult == 1) {
                Debug.Log(
                    "PARSED ENV SCENE | Start: (" +
                    sceneInfo[0] + ", " +
                    sceneInfo[1] + ", " +
                    sceneInfo[2] + ") | Direction: (" +
                    sceneInfo[3] + ", " +
                    sceneInfo[4] + ", " +
                    sceneInfo[5] + ")"
                );

                Debug.Log(
                    "EXPECTED PHYSICS SPAWN | X: " +
                    (3469.07813f - sceneInfo[0]) +
                    " | Z: " +
                    (3864.79688f - sceneInfo[2])
                );
            }

            if (bikeHandle == IntPtr.Zero) {
                Debug.LogError("Rust failed to initialize from ENV.");
                return;
            }

            mm2_get_transform(bikeHandle, transformMatrix);

            Debug.Log(
                "INITIAL BIKE SPAWN | Rust feet: (" +
                transformMatrix[12].ToString("F2") + ", " +
                transformMatrix[13].ToString("F2") + ", " +
                transformMatrix[14].ToString("F2") + ")" +
                " | Unity meters: (" +
                (transformMatrix[12] * FEET_TO_METERS).ToString("F2") + ", " +
                (transformMatrix[13] * FEET_TO_METERS).ToString("F2") + ", " +
                (transformMatrix[14] * FEET_TO_METERS).ToString("F2") + ")"
            );

            Debug.Log("MCM2 ENV successfully loaded into Rust physics.");
        } catch (Exception e) {
            Debug.LogError("ENV INITIALIZATION FAILED: " + e);
            return;
        } finally {
            if (envFilenamePointer != IntPtr.Zero) {
                Marshal.FreeHGlobal(envFilenamePointer);
            }
        }

        MM2TerrainRenderer terrainRenderer =
    GetComponent<MM2TerrainRenderer>();

        if (terrainRenderer != null) {
            terrainRenderer.BuildFromBike(bikeHandle);
        } else {
            Debug.LogWarning(
                "MM2TerrainRenderer component was not found."
            );
        }

        if (riderAnimator != null) {
            riderAnimator.SetBool(IsMovingHash, false);
        }

        if (bikeHandle == IntPtr.Zero) {
            return;
        }

        if (frontShocksFrame != null) {
            originalFrontShocksLocalPosition = frontShocksFrame.localPosition;
        }

        if (rearSwingArmFrame != null) {
            originalRearSwingArmLocalRotation = rearSwingArmFrame.localRotation;
        }

        if (frontWheelVisual != null) {
            originalFrontWheelLocalRotation =
                frontWheelVisual.localRotation;
        }

        if (rearWheelVisual != null) {
            originalRearWheelLocalRotation =
                rearWheelVisual.localRotation;
        }

        if (handlebarsFrame != null) {
            originalHandlebarsLocalRotation =
                handlebarsFrame.localRotation;

            if (frontWheelVisual != null && handlebarsFrame.parent != null) {
                // Find the front axle in the bike frame's local coordinates.
                Vector3 frontAxleInParent =
                    handlebarsFrame.parent.InverseTransformPoint(
                        frontWheelVisual.position
                    );

                // Steering axis runs from the front axle to the handlebars.
                steeringAxisInParent =
                    (handlebarsFrame.localPosition - frontAxleInParent).normalized;
            }
        }
        if (riderLeanSource != null) {
            originalRiderLeanSourceRotation =
                riderLeanSource.localRotation;
        }
    }



    private void FixedUpdate() {
        if (bikeHandle == IntPtr.Zero)
            return;

        float throttle = Input.GetKey(KeyCode.W) ? 1f : 0f;
        float brake = Input.GetKey(KeyCode.S) ? 1f : 0f;
        float steer = 0f;

        if (Input.GetKey(KeyCode.A)) steer = -1f;
        if (Input.GetKey(KeyCode.D)) steer = 1f;

        float lean = 0f;

        if (Input.GetKey(KeyCode.Q)) lean = -1f;
        if (Input.GetKey(KeyCode.E)) lean = 1f;
        currentLeanInput = lean;


        mm2_step(
            bikeHandle,
            throttle,
            brake,
            steer,
            lean,
            Time.fixedDeltaTime
        );

        // Determine rider posture from actual Rust speed.
        // Rust speed is in feet per second.
        float speed = Mathf.Abs(mm2_get_speed(bikeHandle));

        if (!riderIsMoving && speed >= riderMoveStartSpeed) {
            riderIsMoving = true;
        } else if (riderIsMoving && speed <= riderMoveStopSpeed) {
            riderIsMoving = false;
        }
        if (riderAnimator != null) {
            riderAnimator.SetBool(IsMovingHash, riderIsMoving);
        }

        if (Time.frameCount % 30 == 0) {
            Debug.Log(
                "RIDER STATE | Speed: " + speed.ToString("F2") +
                " | Moving: " + riderIsMoving +
                " | Blend: " + riderPostureBlend.ToString("F2") +
                " | Start Threshold: " + riderMoveStartSpeed
            );
        }

        currentSteerShare = mm2_get_bars_share(bikeHandle);

        mm2_get_suspension_frames(bikeHandle, suspensionFrames);

        // Read wheel rotational speeds from Rust.
        mm2_get_wheel_rates(bikeHandle, wheelRates);
        if (Time.frameCount % 30 == 0) {
        }

        // Update front wheel speed when Rust provides a valid rate.
        if (wheelRates[1] > 0.5f) {
            frontWheelRate = wheelRates[0];
        }

        // Update rear wheel speed when Rust provides a valid rate.
        if (wheelRates[3] > 0.5f) {
            rearWheelRate = wheelRates[2];
        }

        // Save previous wheel angles for interpolation.
        previousFrontWheelAngle = currentFrontWheelAngle;
        previousRearWheelAngle = currentRearWheelAngle;

        // Integrate wheel rotation (Rust rates are radians/second).
        currentFrontWheelAngle +=
            frontWheelRate * Time.fixedDeltaTime * Mathf.Rad2Deg;

        currentRearWheelAngle +=
            rearWheelRate * Time.fixedDeltaTime * Mathf.Rad2Deg;

        mm2_get_transform(bikeHandle, transformMatrix);

        Vector3 newPhysicsPosition = new Vector3(
            transformMatrix[12],
            transformMatrix[13],
            transformMatrix[14]
        ) * FEET_TO_METERS;

        Vector3 physicsUp = new Vector3(
            transformMatrix[4],
            transformMatrix[5],
            transformMatrix[6]
        );

        Vector3 physicsForward = new Vector3(
            transformMatrix[8],
            transformMatrix[9],
            transformMatrix[10]
        );

        Quaternion newPhysicsRotation = Quaternion.LookRotation(
            physicsForward,
            physicsUp
        );

        // Store the two most recent physics states.
        if (!hasPhysicsPose) {
            previousPhysicsPosition = newPhysicsPosition;
            currentPhysicsPosition = newPhysicsPosition;

            previousPhysicsRotation = newPhysicsRotation;
            currentPhysicsRotation = newPhysicsRotation;

            hasPhysicsPose = true;
        } else {
            previousPhysicsPosition = currentPhysicsPosition;
            previousPhysicsRotation = currentPhysicsRotation;

            currentPhysicsPosition = newPhysicsPosition;
            currentPhysicsRotation = newPhysicsRotation;
        }
        // WHEEL ROTATION
        // Interpolate wheel angles between physics updates.
        float wheelInterpolation = Mathf.Clamp01(
            (Time.time - Time.fixedTime) / Time.fixedDeltaTime
        );

        // Front wheel.
        if (frontWheelVisual != null) {
            float angle = Mathf.LerpAngle(
                previousFrontWheelAngle,
                currentFrontWheelAngle,
                wheelInterpolation
            );

            frontWheelVisual.localRotation =
                originalFrontWheelLocalRotation *
                Quaternion.AngleAxis(-angle, Vector3.right);
        }

        // Rear wheel.
        if (rearWheelVisual != null) {
            float angle = Mathf.LerpAngle(
                previousRearWheelAngle,
                currentRearWheelAngle,
                wheelInterpolation
            );

            rearWheelVisual.localRotation =
                originalRearWheelLocalRotation *
                Quaternion.AngleAxis(-angle, Vector3.right);
        }
    }


    private void Update() {
        if (bikeHandle == IntPtr.Zero)
            return;

        // PHYSICS INTERPOLATION
        if (visualRoot != null && hasPhysicsPose) {
            float interpolation = Mathf.Clamp01(
                (Time.time - Time.fixedTime) / Time.fixedDeltaTime
            );

            Vector3 interpolatedPosition = Vector3.Lerp(
                previousPhysicsPosition,
                currentPhysicsPosition,
                interpolation
            );

            Quaternion interpolatedRotation = Quaternion.Slerp(
                previousPhysicsRotation,
                currentPhysicsRotation,
                interpolation
            );

            visualRoot.SetPositionAndRotation(
                interpolatedPosition,
                interpolatedRotation
            );
        }

        // HANDLEBAR STEERING
        if (handlebarsFrame != null) {
            visualSteerShare = Mathf.SmoothDamp(
                visualSteerShare,
                currentSteerShare,
                ref visualSteerVelocity,
                handlebarSmoothTime
            );

            float steerAngle =
                visualSteerShare * STEER_LOCK_DEGREES;

            handlebarsFrame.localRotation =
                Quaternion.AngleAxis(
                    steerAngle,
                    steeringAxisInParent
                ) * originalHandlebarsLocalRotation;
        }
        Transform grip = handlebarsFrame.Find("LeftGripTarget");

        if (grip != null && Time.frameCount % 30 == 0) {
        }

        // RIDER LEAN SOURCE
        if (riderLeanSource != null) {
            float targetPitch =
                currentLeanInput * maxRiderPitchDegrees;

            visualRiderPitch = Mathf.SmoothDamp(
                visualRiderPitch,
                targetPitch,
                ref visualRiderPitchVelocity,
                riderBodySmoothTime
            );

            riderLeanSource.localRotation =
                Quaternion.AngleAxis(
                    visualRiderPitch,
                    Vector3.right
                );
        }

        // FRONT SUSPENSION
        if (frontShocksFrame != null &&
            frontShocksFrame.parent != null &&
            visualRoot != null) {
            Vector3 frontSlidePhysicsLocal = new Vector3(
                suspensionFrames[0],
                suspensionFrames[1],
                suspensionFrames[2]
            );

            Vector3 frontSlideWorld =
                visualRoot.TransformVector(
                    frontSlidePhysicsLocal * FEET_TO_METERS
                );

            Vector3 frontSlideParentSpace =
                frontShocksFrame.parent.InverseTransformVector(
                    frontSlideWorld
                );

            frontShocksFrame.localPosition =
                originalFrontShocksLocalPosition + frontSlideParentSpace;
        }

        // REAR SUSPENSION
        if (rearSwingArmFrame != null) {
            float rearAngleDegrees =
                suspensionFrames[3] * Mathf.Rad2Deg;

            rearSwingArmFrame.localRotation =
                originalRearSwingArmLocalRotation *
                Quaternion.AngleAxis(-rearAngleDegrees, Vector3.right);
        }

        // WHEEL ROTATION
        float wheelInterpolation = Mathf.Clamp01(
            (Time.time - Time.fixedTime) / Time.fixedDeltaTime
        );

        if (frontWheelVisual != null) {
            float angle = Mathf.LerpAngle(
                previousFrontWheelAngle,
                currentFrontWheelAngle,
                wheelInterpolation
            );

            frontWheelVisual.localRotation =
                originalFrontWheelLocalRotation *
                Quaternion.AngleAxis(-angle, Vector3.right);
        }

        if (rearWheelVisual != null) {
            float angle = Mathf.LerpAngle(
                previousRearWheelAngle,
                currentRearWheelAngle,
                wheelInterpolation
            );

            rearWheelVisual.localRotation =
                originalRearWheelLocalRotation *
                Quaternion.AngleAxis(-angle, Vector3.right);
        }

        // SYNCHRONIZE LEFT HAND IK TARGET
        if (leftGripSource != null &&
            leftGripSceneTarget != null) {
            leftGripSceneTarget.SetPositionAndRotation(
                leftGripSource.position,
                leftGripSource.rotation
            );
        }
        if (rightGripSource != null &&
    rightGripSceneTarget != null) {
            rightGripSceneTarget.SetPositionAndRotation(
                rightGripSource.position,
                rightGripSource.rotation
            );
        }

        // RIDER SEAT POSITION
        float targetBlend = riderIsMoving ? 1f : 0f;

        riderPostureBlend = Mathf.SmoothDamp(
            riderPostureBlend,
            targetBlend,
            ref riderPostureBlendVelocity,
            seatTransitionSmoothTime
        );

        if (riderPelvisSceneTarget != null &&
            handlebarsFrame != null &&
            handlebarsFrame.parent != null) {
            Transform bikeFrame = handlebarsFrame.parent;
            Transform seat = bikeFrame.Find("SeatCenterSource");

            if (seat != null) {
                Vector3 desiredOffset = Vector3.Lerp(
                    stationaryPelvisOffset,
                    movingPelvisOffset,
                    riderPostureBlend
                );

                Vector3 desiredPelvisPosition =
                    seat.localPosition + desiredOffset;

                riderPelvisSceneTarget.position =
                    bikeFrame.TransformPoint(desiredPelvisPosition);

                // PELVIS TARGET DIAGNOSTIC
                if (Time.frameCount % 60 == 0) {
                    Debug.Log(
                        "PELVIS TARGET | World: " +
                        riderPelvisSceneTarget.position +
                        " | Bike Space: " +
                        bikeFrame.InverseTransformPoint(
                            riderPelvisSceneTarget.position
                        ) +
                        " | Expected: " + desiredPelvisPosition
                    );
                }
            }
        }

        // FOOT TARGET POSITIONING
        if (handlebarsFrame != null &&
            handlebarsFrame.parent != null &&
            leftPegSource != null &&
            rightPegSource != null &&
            leftGroundSource != null &&
            leftFootSceneTarget != null &&
            rightFootSceneTarget != null) {
            Transform bikeFrame = handlebarsFrame.parent;

            // Convert reference positions into bike-local coordinates.
            Vector3 leftGround =
                bikeFrame.InverseTransformPoint(
                    leftGroundSource.position
                );

            Vector3 leftPeg =
                bikeFrame.InverseTransformPoint(
                    leftPegSource.position
                );

            Vector3 rightPeg =
                bikeFrame.InverseTransformPoint(
                    rightPegSource.position
                );

            // Calculate left ankle position for each riding state.
            Vector3 stationaryLeftTarget =
                leftGround + stationaryLeftAnkleOffset;

            Vector3 movingLeftTarget =
                leftPeg + movingLeftAnkleOffset;

            // Blend between planted ground position and left footpeg.
            Vector3 finalLeftTarget = Vector3.Lerp(
                stationaryLeftTarget,
                movingLeftTarget,
                riderPostureBlend
            );

            leftFootSceneTarget.position =
                bikeFrame.TransformPoint(finalLeftTarget);

            // Right foot remains on its peg in both states.
            Vector3 finalRightTarget =
                rightPeg + movingRightAnkleOffset;

            rightFootSceneTarget.position =
                bikeFrame.TransformPoint(finalRightTarget);
        }

        // FOOT TARGET DIAGNOSTIC
        if (Time.frameCount % 30 == 0) {
            Debug.Log(
                "FOOT TARGET BLEND: " +
                riderPostureBlend.ToString("F2")
            );

            if (leftFootSceneTarget != null &&
                rightFootSceneTarget != null &&
                handlebarsFrame != null &&
                handlebarsFrame.parent != null) {
                Transform bikeFrame = handlebarsFrame.parent;

                Debug.Log(
                    "ACTUAL FOOT TARGETS | Left: " +
                    bikeFrame.InverseTransformPoint(
                        leftFootSceneTarget.position
                    ) +
                    " | Right: " +
                    bikeFrame.InverseTransformPoint(
                        rightFootSceneTarget.position
                    )
                );
            } else {
                Debug.LogWarning("One or more foot target references are missing!");
            }
        }

        if (Time.frameCount % 30 == 0 &&
    leftFootSceneTarget != null &&
    rightFootSceneTarget != null) {
            Transform bikeFrame = handlebarsFrame.parent;

            Debug.Log(
                "FOOT TARGETS | Left: " +
                bikeFrame.InverseTransformPoint(leftFootSceneTarget.position) +
                " | Right: " +
                bikeFrame.InverseTransformPoint(rightFootSceneTarget.position)
            );
        }
    }

    private void LateUpdate() {

        // LEFT ARM REACH CHECK
        if (Time.frameCount % 60 == 0 &&
            riderLowerTorso != null &&
            leftGripSceneTarget != null) {
            Transform upper = riderLowerTorso.Find(
                "rider_UprTorso/rider_UprArmL"
            );

            if (upper != null) {
                Transform lower = upper.Find("rider_LwrArmL");
                Transform hand = lower != null
                    ? lower.Find("rider_HandL")
                    : null;

                if (lower != null && hand != null) {
                    float armLength =
                        Vector3.Distance(upper.position, lower.position) +
                        Vector3.Distance(lower.position, hand.position);

                    float requiredReach =
                        Vector3.Distance(upper.position, leftGripSceneTarget.position);

                    float handGap =
                        Vector3.Distance(hand.position, leftGripSceneTarget.position);

                    Debug.Log(
                        "LEFT ARM | Available: " + armLength.ToString("F3") +
                        " | Required: " + requiredReach.ToString("F3") +
                        " | Gap: " + handGap.ToString("F3")
                    );
                }
            }
        }

        // FOOT POSITION DIAGNOSTIC
        if (Time.frameCount % 60 == 0 &&
            riderLowerTorso != null &&
            handlebarsFrame != null) {
            Transform bikeFrame = handlebarsFrame.parent;
            Transform pelvis = riderLowerTorso.parent;

            Transform leftFoot = pelvis.Find(
                "rider_UprLegL/rider_LwrLegL/rider_FootL"
            );

            Transform rightFoot = pelvis.Find(
                "rider_UprLegR/rider_LwrLegR/rider_FootR"
            );

            Transform leftPeg = bikeFrame.Find("LeftPegSource");
            Transform rightPeg = bikeFrame.Find("RightPegSource");
            Transform ground = bikeFrame.Find("LeftGroundSource");

            if (leftFoot != null && rightFoot != null) {
                Debug.Log(
                    "LEFT FOOT: " +
                    bikeFrame.InverseTransformPoint(leftFoot.position) +
                    " | RIGHT FOOT: " +
                    bikeFrame.InverseTransformPoint(rightFoot.position)
                );

                Debug.Log(
                    "LEFT PEG: " + leftPeg.localPosition +
                    " | RIGHT PEG: " + rightPeg.localPosition +
                    " | GROUND: " + ground.localPosition
                );
            }
        }

        if (Time.frameCount % 60 == 0 &&
    riderLowerTorso != null &&
    handlebarsFrame != null &&
    riderPelvisSceneTarget != null) {
            Transform bikeFrame = handlebarsFrame.parent;
            Transform pelvis = riderLowerTorso.parent;

            Debug.Log(
                "PELVIS RESULT | Actual: " +
                bikeFrame.InverseTransformPoint(pelvis.position) +
                " | Target: " +
                bikeFrame.InverseTransformPoint(
                    riderPelvisSceneTarget.position
                )
            );
        }
    }

    private void OnDestroy() {
        if (bikeHandle != IntPtr.Zero) {
            mm2_destroy_bike(bikeHandle);
            bikeHandle = IntPtr.Zero;
        }
    }
}
