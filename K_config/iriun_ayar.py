"""Iriun kamera ayarlarini (ISO, pozlama, odak) her seferinde ayni degere getirir.

    python iriun_ayar.py kaydet     ayarlari telefonda elle yap, sonra bunu calistir: cubuklarin yerini okur
    python iriun_ayar.py uygula     her seferinde: cubuklari kaydedilen yere getirir ve dogrular
    python iriun_ayar.py esle       bir kez: telefonu Wi-Fi icin eslestirir (Android 11+)

Baglanti: USB takiliysa USB, degilse Wi-Fi kullanilir.
  USB   : "USB hata ayiklama" acik olmali.
  Wi-Fi : "Kablosuz hata ayiklama" acik, telefon ve laptop ayni Wi-Fi'da olmali.
Telefon yatay, ekran kilidi acik olmali.
"""
import atexit
import glob
import json
import os
import re
import shutil
import subprocess
import sys
import time
import zlib

import numpy as np

PKG = "com.jacksoftw.webcam"
HERE = os.path.dirname(os.path.abspath(__file__))
STEPS = os.path.join(HERE, "iriun_ayar.json")

# Iriun arayuzunun 2400x1080 ekrandaki yerleri (sagdaki menu en alta kaydirilmisken)
SCREEN = (2400, 1080)
ICON_X = 2213
SLIDERS = [("ISO", 475), ("Pozlama", 607), ("Odak", 1013)]     # ad, simgenin y'si
BAR_Y, BAR_X0, BAR_X1 = 955, 445, 2183                          # cubugun yeri
TOL = 3                                                        # kabul edilen sapma (piksel)
WIFI_PORT = "5038"                  # Wi-Fi icin ayri adb sunucusu: Iriun'un eski adb'siyle cakismasin
SEARCH_TIME = 20                    # telefonu Wi-Fi'da otomatik arama suresi (sn)



def running_adb():
    """Su an calisan adb (genelde Iriun'unki). USB'de onu kullaniriz ki Iriun'un baglantisi kopmasin."""
    if os.name != "nt":
        return None
    r = subprocess.run(["powershell", "-NoProfile", "-Command",
                        "(Get-Process adb -ErrorAction SilentlyContinue | Select-Object -First 1).Path"],
                       capture_output=True, text=True)
    p = r.stdout.strip()
    return p if p and os.path.exists(p) else None


def all_adbs():
    x = os.path.expandvars
    cands = [running_adb(), shutil.which("adb"),
             x(r"%LOCALAPPDATA%\Android\Sdk\platform-tools\adb.exe"),
             x(r"%LOCALAPPDATA%\Microsoft\WinGet\Links\adb.exe"),
             *glob.glob(x(r"%LOCALAPPDATA%\Microsoft\WinGet\Packages\Google.PlatformTools*\platform-tools\adb.exe")),
             *glob.glob(r"C:\Program Files\WinGet\Packages\Google.PlatformTools*\platform-tools\adb.exe"),
             r"C:\Program Files (x86)\Iriun Webcam\adb.exe"]
    out = []
    for p in cands:
        if p and os.path.exists(p) and p not in out:
            out.append(p)
    return out


def adb_version(path):
    r = subprocess.run([path, "version"], capture_output=True, text=True)
    m = re.search(r"^Version (\d+)", r.stdout, re.M)
    return int(m.group(1)) if m else 0


def wifi_adb():
    """Kablosuz eslestirme icin adb 30+ gerekir; bulunanlarin en yenisini sec."""
    v, path = max(((adb_version(p), p) for p in all_adbs()), default=(0, None))
    if v < 30:
        sys.exit("Wi-Fi icin yeni adb gerekli. Kur:  winget install Google.PlatformTools\n"
                 "Sonra yeni bir terminal acip tekrar dene.")
    atexit.register(subprocess.run, [path, "-P", WIFI_PORT, "kill-server"], capture_output=True)
    return path


class Phone:
    def __init__(self, wifi_only=False):
        ready = []
        if not wifi_only:
            adbs = all_adbs()
            if adbs:
                self.cmd = [adbs[0]]
                ready = [x for x in self.ready() if not self.is_wifi(x)]
        if not ready:
            print("Wi-Fi'da araniyor...")
            self.cmd = [wifi_adb(), "-P", WIFI_PORT]
            self.connect_wifi()
            ready = [x for x in self.ready() if self.is_wifi(x)]
        if not ready:
            sys.exit("Telefon bulunamadi.\n"
                     "USB  : kabloyu ve 'USB hata ayiklama' ayarini kontrol et.\n"
                     "Wi-Fi: 'Kablosuz hata ayiklama' acik mi, ikisi ayni agda mi? Ilk kez ise: python iriun_ayar.py esle")
        # Ayni telefon birden fazla adla gorunebilir (IP ve mDNS): gercek seri numarasina bak.
        if len({self.run("-s", x, "shell", "getprop", "ro.serialno").strip() or x for x in ready}) > 1:
            sys.exit(f"Birden fazla cihaz bagli: {ready}. Sadece telefonu bagli birak.")
        self.serial = ready[0]
        print("Baglanti:", "Wi-Fi" if self.is_wifi(self.serial) else "USB")

    @staticmethod
    def is_wifi(serial):
        return ":" in serial or "_adb-tls" in serial

    def run(self, *args):
        try:
            r = subprocess.run([*self.cmd, *args], capture_output=True, text=True, timeout=20)
        except subprocess.TimeoutExpired:
            return "zaman asimi"
        return r.stdout + r.stderr

    def ready(self):
        rows = [l.split() for l in self.run("devices").splitlines() if "\t" in l]
        if any(x[1] == "unauthorized" for x in rows):
            sys.exit("Telefonda 'hata ayiklamaya izin ver' penceresini onayla, sonra tekrar dene.")
        return [x[0] for x in rows if x[1] == "device"]

    def connect_wifi(self):
        # Kablosuz hata ayiklamanin portu her acilista degisir; adb mDNS ile kendisi bulur.
        end = time.time() + SEARCH_TIME
        while time.time() < end:
            for line in self.run("mdns", "services").splitlines():
                if "_adb-tls-connect" in line:
                    self.run("connect", line.split()[-1])
            if self.ready():
                return
            time.sleep(1)
        print("\nOtomatik bulunamadi. Telefonda Kablosuz hata ayiklama ANA ekranini ac.\n"
              "'IP adresi ve baglanti noktasi' satirini OLDUGU GIBI yaz (IP:PORT). Port her acilista degisir.")
        for _ in range(3):
            addr = input("IP:PORT (bos = vazgec): ").strip()
            if not addr:
                return
            print(self.run("connect", addr).strip())
            if self.ready():
                return
            print("Olmadi. Kablosuz hata ayiklamayi kapatip ac, ekranda yazan yeni adresi gir.")

    def shell(self, *args):
        r = subprocess.run([*self.cmd, "-s", self.serial, "shell", *map(str, args)],
                           capture_output=True, text=True)
        out = r.stdout + r.stderr
        if "INJECT_EVENTS" in out:
            sys.exit("Telefon bilgisayardan dokunmaya izin vermiyor.\nKomut: " + " ".join(map(str, args)) + "\n" + out.strip())
        if r.returncode != 0 or "SecurityException" in out:
            sys.exit("Telefon komutu reddetti.\nKomut: " + " ".join(map(str, args)) + "\n" + out.strip())
        return out

    def look(self):
        """Ekranin sadece gereken satirlarini alir (tam goruntuden cok daha hizli).
        Donus: (cubuk topuzunun x'i ya da None, sari yani secili simgelerin adlari)"""
        w, h = SCREEN
        bands = [(BAR_Y - 20, 41)] + [(y - 10, 21) for _, y in SLIDERS]
        f = "/data/local/tmp/iriun_ayar.raw"
        cut = "; ".join(f"tail -c +{17 + y * w * 4} {f} | head -c {n * w * 4}" for y, n in bands)
        r = subprocess.run([*self.cmd, "-s", self.serial, "exec-out",
                            f"screencap {f}; (head -c 16 {f}; {cut}) | gzip -1"], capture_output=True)
        try:
            raw = zlib.decompress(r.stdout, 31)
        except zlib.error:
            sys.exit("Ekran okunamadi: " + r.stdout[:200].decode(errors="replace"))
        size = tuple(int(v) for v in np.frombuffer(raw[:8], "<u4"))
        if size != SCREEN:
            sys.exit(f"Ekran {size[0]}x{size[1]}, beklenen {w}x{h}. Telefonu yatay cevir, Iriun on planda olsun.")
        img = np.frombuffer(raw[16:], np.uint8).reshape(-1, w, 4)[:, :, :3].astype(int)
        knob, k = find_knob(img[:41]), 41
        active = []
        for name, _ in SLIDERS:
            c = img[k:k + 21, ICON_X - 40:ICON_X + 40]
            k += 21
            if ((c[..., 0] > 110) & (c[..., 1] > 90) & (c[..., 0] - c[..., 2] > 60)).sum() > 15:
                active.append(name)
        return knob, active

    def swipe(self, x1, y1, x2, y2, ms):
        self.shell("input", "swipe", round(x1), round(y1), round(x2), round(y2), ms)

    def open_iriun(self):
        if PKG in self.shell("dumpsys window | grep mCurrentFocus || true"):
            return
        # --user 0: Samsung Guvenli Klasor / Cift Messenger profillerine dokunma, yoksa SecurityException cikar.
        if PKG not in self.shell("pm", "list", "packages", "--user", "0", PKG):
            sys.exit(f"Telefonda Iriun ({PKG}) bulunamadi.")
        self.shell("input", "keyevent", "KEYCODE_WAKEUP")
        self.shell("monkey", "-p", PKG, "-c", "android.intent.category.LAUNCHER", "1")
        for _ in range(20):
            time.sleep(0.5)
            if PKG in self.shell("dumpsys window | grep mCurrentFocus || true"):
                time.sleep(2)
                return
        sys.exit("Iriun acilmadi. Telefonun ekran kilidini ac ve tekrar dene.")

    def open_slider(self, name):
        """Simgeye dokunup cubugu acar; dogru cubugun acildigini sari simgeden anlar."""
        y = dict(SLIDERS)[name]
        knob, active = self.look()
        for _ in range(5):
            if knob is not None and active == [name]:
                return knob
            others = [n for n in active if n != name]
            if name == "Odak" and others:
                # Acik cubuk odak simgesinin ustunu kapatir: once onu kendi simgesine dokunup kapat.
                self.shell("input", "tap", ICON_X, dict(SLIDERS)[others[0]])
                time.sleep(0.4)
            self.shell("input", "tap", ICON_X, y)
            time.sleep(0.4)
            for _ in range(2):
                knob, active = self.look()
                if knob is not None and active == [name]:
                    return knob
        sys.exit(f"{name} cubugu acilamadi (topuz: {knob}, secili: {active}). Iriun ekraninin goruntusunu gonder.")

    def set_slider(self, name, target):
        """Topuzu hedefe getirir. Her tur ekrandan okuyup duzelttigi icin baslangic yeri onemsizdir."""
        x = self.open_slider(name)
        away = -200 if target > (BAR_X0 + BAR_X1) / 2 else 200
        bias, best = 0, 9999
        for _ in range(7):
            # Once uzaga cek: hem otomatikten cikar, hem her deneme ayni uzunlukta olur.
            self.swipe(x, BAR_Y, np.clip(target + away, BAR_X0, BAR_X1), BAR_Y, 250)
            time.sleep(0.15)
            a = self.look()[0]
            if a is None:
                x = self.open_slider(name)
                continue
            want = target - a
            self.swipe(a, BAR_Y, a + want + bias, BAR_Y, 350)
            time.sleep(0.15)
            x = self.look()[0]
            if x is None:
                x = self.open_slider(name)
            err = target - x
            best = min(best, abs(err))
            if abs(err) <= TOL:
                return x
            bias += err
        sys.exit(f"{name}: cubuk hedefe gelmedi (hedef {target}, simdi {x}). Tekrar dene.")


def find_knob(band):
    """Beyaz yuvarlak topuz: neredeyse tum yukseklikte beyaz olan sutunlar."""
    col = (band.min(axis=2) > 235).sum(axis=0)
    xs = np.flatnonzero(col[BAR_X0 - 25:BAR_X1 + 5] >= 28) + BAR_X0 - 25
    if not 15 <= len(xs) <= 45 or xs[-1] - xs[0] > 45:
        return None
    return int(round((xs[0] + xs[-1]) / 2))


def pair():
    adb = wifi_adb()
    print("adb:", adb)
    print("Telefonda: Ayarlar > Gelistirici secenekleri > Kablosuz hata ayiklama (ac)\n"
          "           > Cihazi eslestirme koduyla esle.  Bu pencere acik kalsin.\n")
    addr = input("Penceredeki IP adresi ve baglanti noktasi: ").strip()
    code = input("6 haneli eslestirme kodu: ").strip()
    r = subprocess.run([adb, "-P", WIFI_PORT, "pair", addr, code], capture_output=True, text=True)
    out = (r.stdout + r.stderr).strip()
    print(out)
    if "Successfully paired" not in out:
        sys.exit("Eslesmedi. Kod suresi dolmus olabilir, telefonda yeni kod acip tekrar dene.")
    Phone(wifi_only=True)
    print("Tamam. Artik kablosuz calisir.")


def prepare(ph):
    ph.open_iriun()
    ph.swipe(ICON_X, 753, ICON_X, 218, 200)     # sagdaki menuyu en alta kaydir
    time.sleep(0.6)


def record(ph):
    prepare(ph)
    d = {name: ph.open_slider(name) for name, _ in SLIDERS}
    with open(STEPS, "w") as f:
        json.dump({"screen": SCREEN, "sliders": d}, f, indent=2)
    print("Kaydedildi:", ", ".join(f"{k} {v}" for k, v in d.items()))


def apply(ph):
    d = json.load(open(STEPS)) if os.path.exists(STEPS) else {}
    if "sliders" not in d:
        sys.exit("Once ayarlari telefonda elle yap, sonra:  python iriun_ayar.py kaydet")
    prepare(ph)
    for name, target in d["sliders"].items():
        print(f"{name}: hedef {target}, olan {ph.set_slider(name, target)}")
    print("Tamam, hepsi yerinde.")


if __name__ == "__main__":
    mode = sys.argv[1] if len(sys.argv) > 1 else ""
    if mode not in ("kaydet", "uygula", "esle"):
        sys.exit(__doc__)
    t0 = time.time()
    if mode == "esle":
        pair()
    else:
        phone = Phone()
        record(phone) if mode == "kaydet" else apply(phone)
        print(f"Sure: {time.time() - t0:.1f} sn")
