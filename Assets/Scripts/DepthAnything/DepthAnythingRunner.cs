
using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using Unity.Sentis;
using Mediapipe.Unity;
using Mediapipe.Unity.Sample;

public class DepthAnythingRunner : MonoBehaviour
{
    [Header("Depth Anything V2")]
    public ModelAsset modelAsset;

    [Header("Optional Displays - Leave Empty")]
    public RawImage webcamDisplay;
    public Renderer depthRenderer;

    [Header("Performance")]
    [Min(1)]
    public int processEveryNFrames = 10;

    [Header("Wall Reference")]
    [Range(5, 30)]
    public int referenceFramesRequired = 12;

    [Range(1, 6)]
    public int fingertipRadius = 2;

    [Header("Debug")]
    public bool showDebugLogs = true;

    private const int WIDTH = 252;
    private const int HEIGHT = 252;
    private const int PIXELS = WIDTH * HEIGHT;

    private Worker worker;
    private Tensor<float> inputTensor;
    private float[] latestDepthValues;

    private float[] wallReference;
    private readonly List<float[]> referenceFrames =
        new List<float[]>();

    private bool cameraReady;
    private bool capturingReference;
    private bool referenceReady;

    private int frameCounter;
    private int depthFrameId;

    private float globalDepthOffset;

    public int DepthFrameId => depthFrameId;
    public bool HasDepth =>
        latestDepthValues != null &&
        latestDepthValues.Length == PIXELS;

    public bool HasWallReference => referenceReady;
    public bool IsCapturingReference => capturingReference;
    public int ReferenceProgress => referenceFrames.Count;
    public int ReferenceTarget => referenceFramesRequired;

    private void Start()
    {
        if (modelAsset == null)
        {
            Debug.LogError(
                "Depth Anything model asset is missing."
            );
            enabled = false;
            return;
        }

        try
        {
            Model model = ModelLoader.Load(modelAsset);

            BackendType backend =
                SystemInfo.supportsComputeShaders
                    ? BackendType.GPUCompute
                    : BackendType.CPU;

            worker = new Worker(model, backend);

            inputTensor = new Tensor<float>(
                new TensorShape(1, 3, HEIGHT, WIDTH)
            );

            Debug.Log(
                "Depth Anything V2 initialized: " + backend
            );

            StartCoroutine(WaitForMediaPipeCamera());
        }
        catch (Exception e)
        {
            Debug.LogError(
                "Depth model initialization failed: " + e
            );
            enabled = false;
        }
    }

    private IEnumerator WaitForMediaPipeCamera()
    {
        while (true)
        {
            var source = ImageSourceProvider.ImageSource;

            if (source != null && source.isPrepared)
            {
                cameraReady = true;

                Debug.Log(
                    "Shared MediaPipe camera ready: " +
                    source.textureWidth + " x " +
                    source.textureHeight
                );

                yield break;
            }

            yield return null;
        }
    }

    private void Update()
    {
        if (!cameraReady || worker == null)
            return;

        var source = ImageSourceProvider.ImageSource;

        if (source == null || !source.isPrepared)
            return;

        Texture cameraTexture = source.GetCurrentTexture();

        if (cameraTexture == null)
            return;

        if (webcamDisplay != null)
            webcamDisplay.texture = cameraTexture;

        frameCounter++;

        if (frameCounter %
            Mathf.Max(1, processEveryNFrames) != 0)
            return;

        ProcessDepth(cameraTexture);
    }

    private void ProcessDepth(Texture cameraTexture)
    {
        try
        {
            TextureConverter.ToTensor(
                cameraTexture,
                inputTensor,
                new TextureTransform().SetDimensions(
                    WIDTH, HEIGHT, 3
                )
            );

            worker.Schedule(inputTensor);

            Tensor<float> output =
                worker.PeekOutput() as Tensor<float>;

            if (output == null)
                return;

            float[] values = output.DownloadToArray();

            if (values == null || values.Length != PIXELS)
            {
                Debug.LogWarning(
                    "Unexpected depth output dimensions."
                );
                return;
            }

            latestDepthValues = values;
            depthFrameId++;

            if (capturingReference)
            {
                referenceFrames.Add(
                    (float[])values.Clone()
                );

                if (referenceFrames.Count >=
                    referenceFramesRequired)
                {
                    FinishWallReference();
                }
            }

            if (referenceReady)
            {
                CalculateGlobalOffset();
            }
        }
        catch (Exception e)
        {
            Debug.LogError(
                "Depth processing error: " + e.Message
            );
        }
    }

    public void StartWallReference()
    {
        referenceFrames.Clear();

        wallReference = null;
        referenceReady = false;
        capturingReference = true;
        globalDepthOffset = 0f;

        Debug.Log(
            "WALL REFERENCE STARTED. Remove your hand."
        );
    }

    private void FinishWallReference()
    {
        capturingReference = false;

        wallReference = new float[PIXELS];

        List<float> samples =
            new List<float>(referenceFrames.Count);

        for (int i = 0; i < PIXELS; i++)
        {
            samples.Clear();

            foreach (float[] frame in referenceFrames)
            {
                float value = frame[i];

                if (IsFinite(value))
                    samples.Add(value);
            }

            wallReference[i] =
                samples.Count > 0
                    ? Median(samples)
                    : float.NaN;
        }

        referenceFrames.Clear();

        referenceReady = true;

        CalculateGlobalOffset();

        Debug.Log(
            "WALL REFERENCE COMPLETE. Press T while touching the wall."
        );
    }

    private void CalculateGlobalOffset()
    {
        if (!referenceReady || !HasDepth)
            return;

        List<float> differences = new List<float>();

        // Sparse image-wide sampling reduces processing cost.
        for (int y = 10; y < HEIGHT - 10; y += 8)
        {
            for (int x = 10; x < WIDTH - 10; x += 8)
            {
                int index = y * WIDTH + x;

                float current = latestDepthValues[index];
                float reference = wallReference[index];

                if (!IsFinite(current) ||
                    !IsFinite(reference))
                    continue;

                differences.Add(current - reference);
            }
        }

        if (differences.Count > 20)
            globalDepthOffset = Median(differences);
    }

    public bool TryGetWallRelativeDepth(
        float normalizedX,
        float normalizedY,
        out float relativeDepth,
        out float fingerDepth,
        out float referenceDepth)
    {
        relativeDepth = 0f;
        fingerDepth = 0f;
        referenceDepth = 0f;

        if (!HasDepth || !referenceReady)
            return false;

        if (!IsFinite(normalizedX) ||
            !IsFinite(normalizedY))
            return false;

        if (normalizedX < 0f || normalizedX > 1f ||
            normalizedY < 0f || normalizedY > 1f)
            return false;

        int centerX = Mathf.RoundToInt(
            normalizedX * (WIDTH - 1)
        );

        int centerY = Mathf.RoundToInt(
            normalizedY * (HEIGHT - 1)
        );

        int radius = Mathf.Max(1, fingertipRadius);

        if (centerX < radius ||
            centerX >= WIDTH - radius ||
            centerY < radius ||
            centerY >= HEIGHT - radius)
            return false;

        List<float> fingerSamples = new List<float>();
        List<float> wallSamples = new List<float>();

        for (int dy = -radius; dy <= radius; dy++)
        {
            for (int dx = -radius; dx <= radius; dx++)
            {
                int index =
                    (centerY + dy) * WIDTH +
                    centerX + dx;

                float current = latestDepthValues[index];
                float reference = wallReference[index];

                if (!IsFinite(current) ||
                    !IsFinite(reference))
                    continue;

                fingerSamples.Add(current);
                wallSamples.Add(reference);
            }
        }

        if (fingerSamples.Count < 5 ||
            wallSamples.Count < 5)
            return false;

        fingerDepth = Median(fingerSamples);
        referenceDepth = Median(wallSamples);

        // Signed difference relative to the empty wall.
        // The model's depth direction is learned by calibration.
        relativeDepth =
            fingerDepth -
            referenceDepth -
            globalDepthOffset;

        return IsFinite(relativeDepth);
    }

    private static bool IsFinite(float value)
    {
        return !float.IsNaN(value) &&
               !float.IsInfinity(value);
    }

    private static float Median(List<float> values)
    {
        values.Sort();

        int middle = values.Count / 2;

        if (values.Count % 2 == 0)
        {
            return (
                values[middle - 1] + values[middle]
            ) * 0.5f;
        }

        return values[middle];
    }

    private void OnDestroy()
    {
        inputTensor?.Dispose();
        worker?.Dispose();

        latestDepthValues = null;
        wallReference = null;
        referenceFrames.Clear();
    }
}
