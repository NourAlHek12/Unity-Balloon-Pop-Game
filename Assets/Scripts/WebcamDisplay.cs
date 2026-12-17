using UnityEngine;
using UnityEngine.UI;

public class WebcamDisplay : MonoBehaviour
{
    public RawImage display;

    private WebCamTexture webcam;

    void Start()
    {
        WebCamDevice[] devices = WebCamTexture.devices;

        if (devices.Length == 0)
        {
            Debug.LogError("No webcam detected!");
            return;
        }

        Debug.Log("Number of cameras: " + devices.Length);

        foreach (var device in devices)
        {
            Debug.Log("Camera: " + device.name);
        }

        webcam = new WebCamTexture(
            devices[0].name,
            1280,
            720,
            30
        );

        display.texture = webcam;

        webcam.Play();
    }

    void OnDestroy()
    {
        if (webcam != null && webcam.isPlaying)
        {
            webcam.Stop();
        }
    }
}