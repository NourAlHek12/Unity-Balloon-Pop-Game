using System;
using UnityEngine;
using UnityEngine.UI;

[DefaultExecutionOrder(100)]
public class WallScreenMapper : MonoBehaviour
{
    [Header("Existing Touch Detector")]
    public HandTouchDetector touchDetector;

    [Header("Screen UI - MUST match balloon play area")]
    public RectTransform screenArea;
    public RectTransform touchMarker;
    public Text coordinateText; // Optional legacy UI Text

    [Header("Calibration")]
    public bool requireTouchForCalibration = true;
    [Tooltip("Accept small calibration / tracking noise at the boundary")]
    [Range(0f, 0.15f)] public float edgeTolerance = 0.025f;

    private readonly Vector2[] cameraCorners = new Vector2[4];
    private readonly double[] h = new double[8];
    private int calibrationIndex;
    private bool calibrated;

    public bool IsCalibrated { get { return calibrated; } }
    public bool HasMappedTouch { get; private set; }
    public Vector2 CurrentTouchUV { get; private set; }

    private static readonly Vector2[] destination = {
        new Vector2(0f, 0f), new Vector2(1f, 0f),
        new Vector2(1f, 1f), new Vector2(0f, 1f)
    };

    private void Start()
    {
        HideMarker();
        Debug.Log("WALL MAPPER: C = start calibration; SPACE = capture TL, TR, BR, BL; X = reset.");
    }

    private void Update()
    {
        if (Input.GetKeyDown(KeyCode.C)) BeginCalibration();
        if (Input.GetKeyDown(KeyCode.X)) ResetCalibration();
        if (Input.GetKeyDown(KeyCode.Space)) CaptureCorner();
    }

    // Runs after the touch detector's Update, so the marker uses the latest contact state.
    private void LateUpdate()
    {
        HasMappedTouch = TryGetMappedTouch(out Vector2 uv);
        if (!HasMappedTouch || screenArea == null || touchMarker == null)
        {
            HideMarker();
            return;
        }

        CurrentTouchUV = uv;
        if (touchMarker.parent != screenArea)
            touchMarker.SetParent(screenArea, false);

        touchMarker.anchorMin = new Vector2(0.5f, 0.5f);
        touchMarker.anchorMax = new Vector2(0.5f, 0.5f);
        touchMarker.pivot = new Vector2(0.5f, 0.5f);
        touchMarker.anchoredPosition = new Vector2(
            (uv.x - 0.5f) * screenArea.rect.width,
            (0.5f - uv.y) * screenArea.rect.height);
        touchMarker.SetAsLastSibling();
        if (!touchMarker.gameObject.activeSelf) touchMarker.gameObject.SetActive(true);

        if (coordinateText != null)
            coordinateText.text = "Mapped: " + uv.x.ToString("F2") + ", " + uv.y.ToString("F2");
    }

    public bool TryGetMappedTouch(out Vector2 screenUV)
    {
        screenUV = Vector2.zero;
        if (!calibrated || touchDetector == null || !touchDetector.IsTouchingWall ||
            !touchDetector.IsHandVisible) return false;
        if (!TryMap(touchDetector.FingertipCameraPosition, out Vector2 raw)) return false;
        if (raw.x < -edgeTolerance || raw.x > 1f + edgeTolerance ||
            raw.y < -edgeTolerance || raw.y > 1f + edgeTolerance) return false;
        screenUV = new Vector2(Mathf.Clamp01(raw.x), Mathf.Clamp01(raw.y));
        return true;
    }

    private void BeginCalibration()
    {
        calibrated = false;
        calibrationIndex = 0;
        HideMarker();
        Debug.Log("SCREEN CALIBRATION: touch physical TOP-LEFT of play rectangle and press SPACE.");
    }

    private void ResetCalibration()
    {
        calibrated = false;
        calibrationIndex = 0;
        HideMarker();
        Debug.Log("Screen calibration reset. Press C to begin.");
    }

    private void CaptureCorner()
    {
        if (calibrated || calibrationIndex >= 4) return;
        if (touchDetector == null || !touchDetector.IsHandVisible)
        {
            Debug.LogWarning("Cannot capture: no tracked hand.");
            return;
        }
        if (requireTouchForCalibration && !touchDetector.IsTouchingWall)
        {
            Debug.LogWarning("Cannot capture: wall touch is FALSE. Hold finger against wall.");
            return;
        }
        cameraCorners[calibrationIndex] = touchDetector.FingertipCameraPosition;
        Debug.Log("Corner " + (calibrationIndex + 1) + " = " + cameraCorners[calibrationIndex]);
        calibrationIndex++;
        if (calibrationIndex == 4)
        {
            calibrated = ValidateCorners() && CalculateHomography();
            if (calibrated) Debug.Log("SCREEN CALIBRATION SUCCESSFUL. Test center and all corners with yellow marker.");
            else Debug.LogError("SCREEN CALIBRATION INVALID. Press C, recapture TL, TR, BR, BL around a NON-CROSSED rectangle.");
            return;
        }
        string[] names = { "TOP-LEFT", "TOP-RIGHT", "BOTTOM-RIGHT", "BOTTOM-LEFT" };
        Debug.Log("Next: touch physical " + names[calibrationIndex] + " and press SPACE.");
    }

    private bool ValidateCorners()
    {
        // Reject self-intersecting and non-convex corner orders.
        float sign = 0f;
        for (int i = 0; i < 4; i++)
        {
            Vector2 a = cameraCorners[i];
            Vector2 b = cameraCorners[(i + 1) % 4];
            Vector2 c = cameraCorners[(i + 2) % 4];
            if (Vector2.Distance(a, b) < 0.035f) return false;
            Vector2 ab = b - a, bc = c - b;
            float cross = ab.x * bc.y - ab.y * bc.x;
            if (Mathf.Abs(cross) < 0.0002f) return false;
            if (i == 0) sign = Mathf.Sign(cross);
            else if (Mathf.Sign(cross) != sign) return false;
        }
        return true;
    }

    private bool CalculateHomography()
    {
        double[,] a = new double[8, 9];
        for (int i = 0; i < 4; i++)
        {
            double x = cameraCorners[i].x, y = cameraCorners[i].y;
            double u = destination[i].x, v = destination[i].y;
            int r = 2 * i;
            a[r, 0] = x; a[r, 1] = y; a[r, 2] = 1;
            a[r, 6] = -u * x; a[r, 7] = -u * y; a[r, 8] = u;
            a[r + 1, 3] = x; a[r + 1, 4] = y; a[r + 1, 5] = 1;
            a[r + 1, 6] = -v * x; a[r + 1, 7] = -v * y; a[r + 1, 8] = v;
        }
        for (int col = 0; col < 8; col++)
        {
            int pivot = col;
            for (int row = col + 1; row < 8; row++)
                if (Math.Abs(a[row, col]) > Math.Abs(a[pivot, col])) pivot = row;
            if (Math.Abs(a[pivot, col]) < 1e-10) return false;
            if (pivot != col)
                for (int j = 0; j < 9; j++)
                {
                    double temp = a[col, j]; a[col, j] = a[pivot, j]; a[pivot, j] = temp;
                }
            double divisor = a[col, col];
            for (int j = col; j < 9; j++) a[col, j] /= divisor;
            for (int row = 0; row < 8; row++)
            {
                if (row == col) continue;
                double factor = a[row, col];
                for (int j = col; j < 9; j++) a[row, j] -= factor * a[col, j];
            }
        }
        for (int i = 0; i < 8; i++) h[i] = a[i, 8];
        return true;
    }

    private bool TryMap(Vector2 cameraPosition, out Vector2 uv)
    {
        uv = Vector2.zero;
        double x = cameraPosition.x, y = cameraPosition.y;
        double denominator = h[6] * x + h[7] * y + 1.0;
        if (Math.Abs(denominator) < 1e-10) return false;
        double u = (h[0] * x + h[1] * y + h[2]) / denominator;
        double v = (h[3] * x + h[4] * y + h[5]) / denominator;
        if (double.IsNaN(u) || double.IsNaN(v) || double.IsInfinity(u) || double.IsInfinity(v)) return false;
        uv = new Vector2((float)u, (float)v);
        return true;
    }

    private void HideMarker()
    {
        HasMappedTouch = false;
        if (touchMarker != null && touchMarker.gameObject.activeSelf)
            touchMarker.gameObject.SetActive(false);
    }
}
