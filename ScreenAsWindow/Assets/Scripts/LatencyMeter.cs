// End-to-end latency measurement (L key).
// A special marker suddenly appears on the laptop screen; the time until the camera frame that shows it is measured.
// This time = screen refresh + exposure + transfer from the phone + marker detection + delivery to the main thread.
// The phone must be still and must see the screen. The result is written to Measurements/latency_*.csv.
using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

public class LatencyMeter : MonoBehaviour
{
    const int Samples = 40;
    public bool Running { get; private set; }
    public string Result { get; private set; } = "";
    /// Measured median (ms); 0 if nothing was measured yet.
    public float MedianMs { get; private set; }

    MarkerOverlay overlay;
    readonly List<float> ms = new List<float>();
    bool shown;
    double shownAt, nextAt;
    int missed;

    void Start() { overlay = GetComponent<MarkerOverlay>(); }

    static double Now => Time.realtimeSinceStartupAsDouble;

    public void Begin()
    {
        if (Running) { Stop("cancelled"); return; }
        ms.Clear(); missed = 0; Running = true; Result = "measuring, hold the phone still";
        Set(false);
        nextAt = Now + 0.8;
    }

    /// On every new camera frame: was the special marker seen in it?
    public void OnFrame(bool seen)
    {
        if (!Running || !shown || !seen) return;
        ms.Add((float)((Now - shownAt) * 1000));
        Set(false);
        // Random wait, so that the measurement does not lock to the camera frame phase.
        nextAt = Now + 0.45 + 0.3 * UnityEngine.Random.value;
        Result = $"measuring {ms.Count}/{Samples}";
        if (ms.Count >= Samples) Finish();
    }

    void Update()
    {
        if (!Running || Now < nextAt) return;
        if (!shown) { Set(true); shownAt = Now; nextAt = Now + 1.5; }
        else
        {
            Set(false); nextAt = Now + 0.6;                    // not seen within 1.5 s
            if (++missed > 8) Stop("marker not seen, point the phone at the screen");
        }
    }

    void Set(bool on) { shown = on; overlay.ShowLatencyMarker(on); }

    void Stop(string why) { Running = false; Set(false); Result = "latency: " + why; }

    void Finish()
    {
        var s = new List<float>(ms);
        s.Sort();
        MedianMs = s[s.Count / 2];
        var inv = System.Globalization.CultureInfo.InvariantCulture;
        string path = Path.Combine(MonitorTracker.MeasurementDir(), $"latency_{DateTime.Now:yyyyMMdd_HHmmss}.csv");
        using (var w = new StreamWriter(path))
        {
            w.WriteLine("latency_ms");
            foreach (float m in ms) w.WriteLine(m.ToString("F1", inv));
        }
        Stop($"median {MedianMs:F0} ms (min {s[0]:F0}, p90 {s[(int)(s.Count * 0.9f)]:F0})");
        Debug.Log("[Latency] " + Result);
    }
}
