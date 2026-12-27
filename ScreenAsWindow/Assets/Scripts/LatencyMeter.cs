// Uctan uca gecikme olcumu (L tusu).
// Laptop ekraninda ozel bir marker aniden gosterilir; kamerada goruldugu kareye kadar gecen sure olculur.
// Bu sure = ekran tazeleme + pozlama + telefondan aktarim + marker tespiti + ana thread'e ulasma.
// Telefon sabit durmali ve ekrani gormeli. Sonuc Measurements/latency_*.csv dosyasina yazilir.
using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

public class LatencyMeter : MonoBehaviour
{
    const int Samples = 40;
    public bool Running { get; private set; }
    public string Result { get; private set; } = "";
    /// Olculen medyan (ms); olcum yapilmadiysa 0.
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
        if (Running) { Stop("iptal edildi"); return; }
        ms.Clear(); missed = 0; Running = true; Result = "olculuyor, telefonu sabit tut";
        Set(false);
        nextAt = Now + 0.8;
    }

    /// Her yeni kamera karesinde: ozel marker bu karede goruldu mu?
    public void OnFrame(bool seen)
    {
        if (!Running || !shown || !seen) return;
        ms.Add((float)((Now - shownAt) * 1000));
        Set(false);
        // Rastgele bekleme: olcum kamera kare fazina kilitlenmesin.
        nextAt = Now + 0.45 + 0.3 * UnityEngine.Random.value;
        Result = $"olculuyor {ms.Count}/{Samples}";
        if (ms.Count >= Samples) Finish();
    }

    void Update()
    {
        if (!Running || Now < nextAt) return;
        if (!shown) { Set(true); shownAt = Now; nextAt = Now + 1.5; }
        else
        {
            Set(false); nextAt = Now + 0.6;                    // 1.5 sn'de gorulmedi
            if (++missed > 8) Stop("marker gorulmedi, telefonu ekrana dogrult");
        }
    }

    void Set(bool on) { shown = on; overlay.ShowLatencyMarker(on); }

    void Stop(string why) { Running = false; Set(false); Result = "gecikme: " + why; }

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
        Stop($"medyan {MedianMs:F0} ms (en az {s[0]:F0}, %90 {s[(int)(s.Count * 0.9f)]:F0})");
        Debug.Log("[Latency] " + Result);
    }
}
