
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using Mediapipe.Tasks.Vision.HandLandmarker;

public class HandTouchDetector : MonoBehaviour
{
    [Header("MediaPipe")]
    [SerializeField]
    private Mediapipe.Unity.Sample.HandLandmarkDetection.HandLandmarkerRunner
        handLandmarkerRunner;

    [Header("Depth Anything")]
    [SerializeField]
    private DepthAnythingRunner depthRunner;

    [Header("Coordinate Alignment")]
    [SerializeField]
    private bool flipDepthX = false;

    [SerializeField]
    private bool flipDepthY = true;

    [Header("Touch Cube")]
    [SerializeField]
    private Image cubeImage;

    [SerializeField]
    private Renderer cubeRenderer;

    [SerializeField]
    private bool positionCubeAutomatically = true;

    [SerializeField]
    private Vector2 cubeSize = new Vector2(45f, 45f);

    [SerializeField]
    private float cubeBottomOffset = 55f;

    [Header("Calibration")]
    [Min(10)]
    [SerializeField]
    private int calibrationSamplesRequired = 20;

    [Min(0.00001f)]
    [SerializeField]
    private float minimumCalibrationSeparation = 0.002f;

    [Range(0.02f, 0.5f)]
    [SerializeField]
    private float calibrationRegionRadius = 0.12f;

    [Header("Filtering")]
    [Range(3, 11)]
    [SerializeField]
    private int smoothingWindow = 5;

    [Range(1, 10)]
    [SerializeField]
    private int requiredConsecutiveFrames = 3;

    [Range(0f, 0.4f)]
    [SerializeField]
    private float hysteresisFraction = 0.15f;

    [Header("Optional UI")]
    [SerializeField]
    private RectTransform fingertipMarker;

    [SerializeField]
    private RectTransform canvasRect;

    [SerializeField]
    private Text statusText;

    [Header("Debug")]
    [SerializeField]
    private bool showDebugLogs = true;

    private readonly object dataLock = new object();

    private float fingertipX;
    private float fingertipY;
    private bool handDetected;

    private int handResultVersion;
    private int lastObservedHandVersion = -1;

    private float lastHandTime;
    private float lastDepthTime;

    private const float HAND_TIMEOUT = 1f;
    private const float DEPTH_TIMEOUT = 2f;

    private int lastProcessedDepthFrame = -1;

    private enum CalibrationMode
    {
        None,
        Touch,
        Away
    }

    private CalibrationMode calibrationMode =
        CalibrationMode.None;

    private readonly List<float> touchSamples =
        new List<float>();

    private readonly List<float> awaySamples =
        new List<float>();

    private readonly List<float> recentMeasurements =
        new List<float>();

    private float touchXSum;
    private float touchYSum;
    private float awayXSum;
    private float awayYSum;

    private float calibrationCenterX;
    private float calibrationCenterY;

    private float touchMedian;
    private float awayMedian;
    private float threshold;
    private float hysteresisMargin;

    private bool touchIsLower;
    private bool calibrated;
    private bool currentlyTouching;

    private int touchCount;
    private int awayCount;

    private Material cubeMaterial;
    private float nextDebugLogTime;

    // Main-thread snapshots: mapper/game must not read worker-thread fields directly.
    private Vector2 latestFingertip;
    private bool latestHandVisible;

    public bool IsTouchingWall => currentlyTouching && latestHandVisible;
    public bool IsHandVisible => latestHandVisible;
    public Vector2 FingertipCameraPosition => latestFingertip;

    private void OnEnable()
    {
        if (handLandmarkerRunner != null)
        {
            handLandmarkerRunner.OnHandResult +=
                OnHandResult;
        }
    }

    private void OnDisable()
    {
        if (handLandmarkerRunner != null)
        {
            handLandmarkerRunner.OnHandResult -=
                OnHandResult;
        }
    }

    private void Start()
    {
        if (handLandmarkerRunner == null)
            Debug.LogError("HandLandmarkerRunner missing.");

        if (depthRunner == null)
            Debug.LogError("DepthAnythingRunner missing.");

        if (cubeRenderer != null)
            cubeMaterial = cubeRenderer.material;

        if (cubeImage != null &&
            positionCubeAutomatically)
        {
            RectTransform rect =
                cubeImage.rectTransform;

            rect.anchorMin = new Vector2(0.5f, 0f);
            rect.anchorMax = new Vector2(0.5f, 0f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.sizeDelta = cubeSize;
            rect.anchoredPosition =
                new Vector2(0f, cubeBottomOffset);
        }

        SetCubeColor(Color.black);

        SetStatus(
            "Remove your hand and press W."
        );

        Debug.Log("=== WALL TOUCH SYSTEM V2 ===");
        Debug.Log("W = Capture empty wall");
        Debug.Log("T = Touch calibration");
        Debug.Log("N = Away calibration");
        Debug.Log("R = Reset");
    }

    private void OnHandResult(HandLandmarkerResult result)
    {
        bool detected = false;
        float x = 0f;
        float y = 0f;

        if (result.handLandmarks != null &&
            result.handLandmarks.Count > 0)
        {
            var hand = result.handLandmarks[0];

            if (hand.landmarks != null &&
                hand.landmarks.Count > 8)
            {
                var tip = hand.landmarks[8];

                x = tip.x;
                y = tip.y;
                detected = true;
            }
        }

        // Background-thread-safe data transfer.
        // Do not call Unity Time or UI APIs here.
        lock (dataLock)
        {
            fingertipX = x;
            fingertipY = y;
            handDetected = detected;
            handResultVersion++;
        }
    }

    private void Update()
    {
        HandleKeys();

        float x;
        float y;
        bool detected;
        int version;

        lock (dataLock)
        {
            x = fingertipX;
            y = fingertipY;
            detected = handDetected;
            version = handResultVersion;
        }

        float now = Time.realtimeSinceStartup;

        if (version != lastObservedHandVersion)
        {
            lastObservedHandVersion = version;
            lastHandTime = now;
        }

        bool handValid =
            detected &&
            version > 0 &&
            now - lastHandTime <= HAND_TIMEOUT;

        latestHandVisible = handValid;
        if (handValid) latestFingertip = new Vector2(x, y);

        if (!handValid)
        {
            if (fingertipMarker != null)
                fingertipMarker.gameObject.SetActive(false);

            ResetTouchState();

            if (depthRunner != null &&
                depthRunner.IsCapturingReference)
            {
                SetStatus(
                    "Capturing wall: " +
                    depthRunner.ReferenceProgress + "/" +
                    depthRunner.ReferenceTarget
                );
            }
            else if (depthRunner != null &&
                     depthRunner.HasWallReference &&
                     !calibrated &&
                     calibrationMode == CalibrationMode.None)
            {
                SetStatus("Wall ready. Press T while touching.");
            }
            else if (calibrationMode == CalibrationMode.None &&
                     calibrated)
            {
                SetStatus("Hand not detected");
            }

            return;
        }

        UpdateFingertipMarker(x, y);

        if (depthRunner == null ||
            !depthRunner.HasWallReference)
        {
            ResetTouchState();
            SetStatus("Capture empty wall first: W");
            return;
        }

        int frameId = depthRunner.DepthFrameId;

        if (frameId == lastProcessedDepthFrame)
        {
            if (now - lastDepthTime > DEPTH_TIMEOUT)
            {
                ResetTouchState();
                SetStatus("Waiting for fresh depth...");
            }
            return;
        }

        lastProcessedDepthFrame = frameId;
        lastDepthTime = now;

        float depthX = flipDepthX ? 1f - x : x;
        float depthY = flipDepthY ? 1f - y : y;

        if (!depthRunner.TryGetWallRelativeDepth(
            depthX,
            depthY,
            out float relativeDepth,
            out float fingerDepth,
            out float wallDepth))
        {
            ResetTouchState();
            SetStatus("Invalid depth sample");
            return;
        }

        AddMeasurement(relativeDepth);

        float stableDepth =
            Median(recentMeasurements);

        if (calibrationMode != CalibrationMode.None)
        {
            CollectCalibration(stableDepth, x, y);
            return;
        }

        if (!calibrated)
        {
            ResetTouchState();
            SetStatus("Press T while touching wall.");
            return;
        }

        // Do not restrict touches to the center calibration point.
        // A single depth threshold is still an approximation; verify contact
        // across the wall and recalibrate if perspective causes errors.

        DetectTouch(stableDepth);

        if (showDebugLogs && now >= nextDebugLogTime)
        {
            nextDebugLogTime = now + 0.25f;
            Debug.Log(
                "WALL TOUCH | Relative: " +
                stableDepth.ToString("F5") +
                " | Finger: " +
                fingerDepth.ToString("F5") +
                " | Wall: " +
                wallDepth.ToString("F5") +
                " | Threshold: " +
                threshold.ToString("F5") +
                " | Touching: " +
                currentlyTouching
            );
        }
    }

    private void HandleKeys()
    {
        if (Input.GetKeyDown(KeyCode.W))
        {
            if (depthRunner != null)
            {
                ResetCalibration();
                depthRunner.StartWallReference();
                SetStatus("Capturing empty wall...");
            }
        }

        if (Input.GetKeyDown(KeyCode.T))
            StartTouchCalibration();

        if (Input.GetKeyDown(KeyCode.N))
            StartAwayCalibration();

        if (Input.GetKeyDown(KeyCode.R))
            ResetCalibration();
    }

    private void StartTouchCalibration()
    {
        if (depthRunner == null ||
            !depthRunner.HasWallReference)
        {
            Debug.LogWarning(
                "Capture empty wall first using W."
            );
            return;
        }

        touchSamples.Clear();
        awaySamples.Clear();
        recentMeasurements.Clear();

        touchXSum = 0f;
        touchYSum = 0f;
        awayXSum = 0f;
        awayYSum = 0f;

        calibrated = false;
        calibrationMode = CalibrationMode.Touch;

        ResetTouchState();

        SetStatus("Touch calibration started.");
        Debug.Log("TOUCH CALIBRATION STARTED");
    }

    private void StartAwayCalibration()
    {
        if (touchSamples.Count <
            calibrationSamplesRequired)
        {
            Debug.LogWarning(
                "Finish touch calibration first."
            );
            return;
        }

        awaySamples.Clear();
        recentMeasurements.Clear();

        awayXSum = 0f;
        awayYSum = 0f;

        calibrationMode = CalibrationMode.Away;

        ResetTouchState();

        SetStatus("Away calibration started.");
        Debug.Log("AWAY CALIBRATION STARTED");
    }

    private void CollectCalibration(
        float value,
        float x,
        float y)
    {
        if (calibrationMode == CalibrationMode.Touch)
        {
            touchSamples.Add(value);
            touchXSum += x;
            touchYSum += y;

            SetStatus(
                "Touch calibration: " +
                touchSamples.Count + "/" +
                calibrationSamplesRequired
            );

            if (touchSamples.Count >=
                calibrationSamplesRequired)
            {
                touchMedian = Median(touchSamples);

                calibrationMode = CalibrationMode.None;

                Debug.Log(
                    "TOUCH CALIBRATION COMPLETE: " +
                    touchMedian.ToString("F5")
                );

                SetStatus(
                    "Move finger 5 cm away and press N."
                );
            }
        }
        else if (calibrationMode == CalibrationMode.Away)
        {
            awaySamples.Add(value);
            awayXSum += x;
            awayYSum += y;

            SetStatus(
                "Away calibration: " +
                awaySamples.Count + "/" +
                calibrationSamplesRequired
            );

            if (awaySamples.Count >=
                calibrationSamplesRequired)
            {
                awayMedian = Median(awaySamples);
                calibrationMode = CalibrationMode.None;

                FinishCalibration();
            }
        }
    }

    private void FinishCalibration()
    {
        float separation =
            Mathf.Abs(touchMedian - awayMedian);

        float touchX = touchXSum / touchSamples.Count;
        float touchY = touchYSum / touchSamples.Count;

        float awayX = awayXSum / awaySamples.Count;
        float awayY = awayYSum / awaySamples.Count;

        calibrationCenterX =
            (touchX + awayX) * 0.5f;

        calibrationCenterY =
            (touchY + awayY) * 0.5f;

        float movement = Vector2.Distance(
            new Vector2(touchX, touchY),
            new Vector2(awayX, awayY)
        );

        Debug.Log(
            "CALIBRATION | Touch: " +
            touchMedian.ToString("F5") +
            " | Away: " +
            awayMedian.ToString("F5") +
            " | Separation: " +
            separation.ToString("F5") +
            " | Movement: " +
            movement.ToString("F3")
        );

        if (separation < minimumCalibrationSeparation ||
            movement > calibrationRegionRadius)
        {
            calibrated = false;
            ResetTouchState();

            Debug.LogWarning(
                "CALIBRATION FAILED. Check separation and position."
            );

            SetStatus("Calibration failed. Press T again.");
            return;
        }

        touchIsLower = touchMedian < awayMedian;

        threshold =
            (touchMedian + awayMedian) * 0.5f;

        hysteresisMargin =
            separation * hysteresisFraction;

        calibrated = true;

        recentMeasurements.Clear();
        ResetTouchState();

        Debug.Log(
            "CALIBRATION SUCCESS | Threshold: " +
            threshold.ToString("F5") +
            " | Touch lower: " + touchIsLower
        );

        SetStatus("Calibration successful. Detection active.");
    }

    private void DetectTouch(float value)
    {
        float touchBoundary =
            touchIsLower
                ? threshold - hysteresisMargin
                : threshold + hysteresisMargin;

        float awayBoundary =
            touchIsLower
                ? threshold + hysteresisMargin
                : threshold - hysteresisMargin;

        bool touchEvidence =
            touchIsLower
                ? value <= touchBoundary
                : value >= touchBoundary;

        bool awayEvidence =
            touchIsLower
                ? value >= awayBoundary
                : value <= awayBoundary;

        if (touchEvidence)
        {
            touchCount++;
            awayCount = 0;
        }
        else if (awayEvidence)
        {
            awayCount++;
            touchCount = 0;
        }
        else
        {
            touchCount = 0;
            awayCount = 0;
        }

        if (!currentlyTouching &&
            touchCount >= requiredConsecutiveFrames)
        {
            currentlyTouching = true;
        }

        if (currentlyTouching &&
            awayCount >= requiredConsecutiveFrames)
        {
            currentlyTouching = false;
        }

        SetCubeColor(
            currentlyTouching
                ? Color.yellow
                : Color.black
        );

        SetStatus(
            currentlyTouching
                ? "TOUCHING WALL"
                : "NOT TOUCHING"
        );
    }

    private void ResetTouchState()
    {
        currentlyTouching = false;
        touchCount = 0;
        awayCount = 0;

        SetCubeColor(Color.black);
    }

    private void ResetCalibration()
    {
        calibrated = false;
        calibrationMode = CalibrationMode.None;

        touchSamples.Clear();
        awaySamples.Clear();
        recentMeasurements.Clear();

        ResetTouchState();

        SetStatus("Remove hand and press W.");
    }

    private void AddMeasurement(float value)
    {
        recentMeasurements.Add(value);

        while (recentMeasurements.Count >
            smoothingWindow)
        {
            recentMeasurements.RemoveAt(0);
        }
    }

    private static float Median(List<float> values)
    {
        if (values.Count == 0)
            return 0f;

        List<float> sorted = new List<float>(values);
        sorted.Sort();

        int middle = sorted.Count / 2;

        if (sorted.Count % 2 == 0)
        {
            return (
                sorted[middle - 1] + sorted[middle]
            ) * 0.5f;
        }

        return sorted[middle];
    }

    private void SetCubeColor(Color color)
    {
        if (cubeImage != null)
            cubeImage.color = color;

        if (cubeMaterial != null)
            cubeMaterial.color = color;
    }

    private void UpdateFingertipMarker(float x, float y)
    {
        if (fingertipMarker == null ||
            canvasRect == null)
            return;

        fingertipMarker.gameObject.SetActive(true);

        fingertipMarker.anchoredPosition =
            new Vector2(
                (x - 0.5f) * canvasRect.rect.width,
                ((1f - y) - 0.5f) *
                canvasRect.rect.height
            );
    }

    private void SetStatus(string message)
    {
        if (statusText != null)
            statusText.text = message;
    }
}
