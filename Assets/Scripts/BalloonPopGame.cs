using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// Balloon game controlled by MediaPipe fingertip position; depth/wall calibration is NOT required.
// Assign cameraArea to the RectTransform covering the visible webcam image.
[DefaultExecutionOrder(300)]
public class BalloonPopGame : MonoBehaviour
{
    [Header("Hand Tracking (not wall touch)")]
    public HandTouchDetector handDetector;
    [Tooltip("RectTransform covering the ACTUAL webcam picture, excluding gray side bars")]
    public RectTransform cameraArea;
    [Tooltip("Flip fingertip horizontally if its visual position is mirrored")]
    public bool flipX = false;
    public bool flipY = false;

    [Header("Game UI")]
    public RectTransform gameArea;
    public TMP_Text scoreText;
    [Tooltip("Optional: use only if you want this script to position the marker. Leave empty if FingertipMarker already follows your hand.")]
    public RectTransform gameFingertipMarker;

    [Header("Balloons")]
    [Range(1, 20)] public int balloonCount = 5;
    public Vector2 balloonSize = new Vector2(65f, 85f);
    public float extraHitPadding = 12f;
    public float respawnDelay = 0.9f;
    public float popCooldown = 0.2f;
    public bool enableMouseTesting = true;
    public bool showDebugLogs = false;

    private readonly List<RectTransform> balloons = new List<RectTransform>();
    private readonly Dictionary<RectTransform, float> respawnTimes = new Dictionary<RectTransform, float>();
    private readonly List<RectTransform> ready = new List<RectTransform>();
    private readonly Color[] colors = {
        new Color(1f,.35f,.35f), new Color(.25f,.85f,.45f),
        new Color(.35f,.55f,1f), new Color(1f,.75f,.2f),
        new Color(.7f,.35f,.95f)
    };
    private Sprite balloonSprite;
    private int score;
    private float nextPopTime;

    private void Start()
    {
        if (handDetector == null || cameraArea == null || gameArea == null)
        {
            Debug.LogError("BALLOON GAME: Assign Hand Detector, Camera Area, and Game Area.");
            enabled = false;
            return;
        }
        Canvas.ForceUpdateCanvases();
        balloonSprite = CreateBalloonSprite();
        score = 0;
        UpdateScore();
        for (int i = 0; i < balloonCount; i++) CreateBalloon(i);
        if (gameFingertipMarker != null) gameFingertipMarker.gameObject.SetActive(false);
        Debug.Log("BALLOON GAME READY: hand tracking only. No W/T/N/C calibration required. Mouse clicking also works.");
    }

    private void LateUpdate()
    {
        UpdateRespawns();
        Vector2 fingerLocal = Vector2.zero;
        bool hasFinger = handDetector != null && handDetector.IsHandVisible &&
                         TryCameraPointToGameLocal(handDetector.FingertipCameraPosition, out fingerLocal);

        if (gameFingertipMarker != null)
        {
            gameFingertipMarker.gameObject.SetActive(hasFinger);
            if (hasFinger)
            {
                Vector3 world = gameArea.TransformPoint(new Vector3(fingerLocal.x, fingerLocal.y, 0));
                RectTransform parent = gameFingertipMarker.parent as RectTransform;
                if (parent != null)
                {
                    Vector3 local = parent.InverseTransformPoint(world);
                    gameFingertipMarker.localPosition = new Vector3(local.x, local.y, gameFingertipMarker.localPosition.z);
                }
                gameFingertipMarker.SetAsLastSibling();
            }
        }

        bool hasMouse = false;
        Vector2 mouseLocal = Vector2.zero;
        if (enableMouseTesting && Input.GetMouseButton(0))
        {
            Canvas canvas = gameArea.GetComponentInParent<Canvas>();
            Camera cam = canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.worldCamera : null;
            hasMouse = RectTransformUtility.ScreenPointToLocalPointInRectangle(
                gameArea, Input.mousePosition, cam, out mouseLocal);
        }

        if (Input.GetKeyDown(KeyCode.P))
            Debug.Log("BALLOON DEBUG: hand=" + handDetector.IsHandVisible +
                      " cameraXY=" + handDetector.FingertipCameraPosition +
                      " mapped=" + hasFinger + " gameXY=" + fingerLocal);

        if (Time.time < nextPopTime) return;
        if (hasMouse) CheckCollision(mouseLocal, "MOUSE");
        else if (hasFinger) CheckCollision(fingerLocal, "HAND");
    }

    private bool TryCameraPointToGameLocal(Vector2 xy, out Vector2 local)
    {
        local = Vector2.zero;
        if (cameraArea == null || gameArea == null) return false;
        float x = flipX ? 1f - xy.x : xy.x;
        float y = flipY ? 1f - xy.y : xy.y;
        if (x < 0f || x > 1f || y < 0f || y > 1f) return false;
        Vector3 cameraLocal = new Vector3((x - cameraArea.pivot.x) * cameraArea.rect.width,
            ((1f - y) - cameraArea.pivot.y) * cameraArea.rect.height, 0f);
        Vector3 gameLocal = gameArea.InverseTransformPoint(cameraArea.TransformPoint(cameraLocal));
        local = new Vector2(gameLocal.x, gameLocal.y);
        return true;
    }

    private void CreateBalloon(int index)
    {
        GameObject obj = new GameObject("Balloon_" + index,
            typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        obj.transform.SetParent(gameArea, false);
        RectTransform rect = obj.GetComponent<RectTransform>();
        rect.anchorMin = rect.anchorMax = new Vector2(.5f, .5f);
        rect.pivot = new Vector2(.5f, .5f);
        rect.sizeDelta = balloonSize;
        Image image = obj.GetComponent<Image>();
        image.sprite = balloonSprite;
        image.color = colors[index % colors.Length];
        image.raycastTarget = false;
        balloons.Add(rect);
        PlaceBalloon(rect);
    }

    private void PlaceBalloon(RectTransform balloon)
    {
        // Spawn in the camera image rectangle, not the gray margins of the Canvas.
        Vector3[] corners = new Vector3[4];
        cameraArea.GetWorldCorners(corners);
        Vector3 p0 = gameArea.InverseTransformPoint(corners[0]);
        Vector3 p2 = gameArea.InverseTransformPoint(corners[2]);
        float left = Mathf.Min(p0.x, p2.x) + balloonSize.x * .5f;
        float right = Mathf.Max(p0.x, p2.x) - balloonSize.x * .5f;
        float bottom = Mathf.Min(p0.y, p2.y) + balloonSize.y * .5f;
        float top = Mathf.Max(p0.y, p2.y) - balloonSize.y * .5f;
        if (left > right || bottom > top)
        {
            Debug.LogWarning("BALLOON GAME: Camera Area too small or misassigned. Check cameraArea RectTransform.");
            balloon.anchoredPosition = Vector2.zero;
        }
        else balloon.anchoredPosition = new Vector2(Random.Range(left, right), Random.Range(bottom, top));
        balloon.gameObject.SetActive(true);
    }

    private void CheckCollision(Vector2 local, string source)
    {
        foreach (RectTransform balloon in balloons)
        {
            if (!balloon.gameObject.activeInHierarchy) continue;
            // Elliptical collision area matches the balloon's visible oval.
            Vector2 center = balloon.anchoredPosition;
            float rx = Mathf.Max(1f, balloon.rect.width * .5f + extraHitPadding);
            float ry = Mathf.Max(1f, balloon.rect.height * .5f + extraHitPadding);
            float dx = (local.x - center.x) / rx;
            float dy = (local.y - center.y) / ry;
            if (dx * dx + dy * dy <= 1f)
            {
                balloon.gameObject.SetActive(false);
                score++;
                UpdateScore();
                respawnTimes[balloon] = Time.time + respawnDelay;
                nextPopTime = Time.time + popCooldown;
                Debug.Log("BALLOON POPPED via " + source + "! Score: " + score);
                return;
            }
        }
    }

    private void UpdateRespawns()
    {
        ready.Clear();
        foreach (var entry in respawnTimes)
            if (Time.time >= entry.Value) ready.Add(entry.Key);
        foreach (RectTransform balloon in ready)
        {
            respawnTimes.Remove(balloon);
            PlaceBalloon(balloon);
        }
    }

    private void UpdateScore()
    {
        if (scoreText != null) scoreText.text = "Score: " + score;
    }

    private Sprite CreateBalloonSprite()
    {
        const int w = 128, h = 160;
        Texture2D tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
        tex.filterMode = FilterMode.Bilinear;
        for (int y = 0; y < h; y++)
        for (int x = 0; x < w; x++)
        {
            float nx = (x - w * .5f) / (w * .44f);
            float ny = (y - h * .55f) / (h * .43f);
            float d = nx * nx + ny * ny;
            tex.SetPixel(x, y, d <= 1f ? Color.white : Color.clear);
        }
        tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(.5f,.5f), 100f);
    }

    private void OnDestroy()
    {
        if (balloonSprite == null) return;
        Texture2D tex = balloonSprite.texture;
        Destroy(balloonSprite);
        if (tex != null) Destroy(tex);
    }
}
