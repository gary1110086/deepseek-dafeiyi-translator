using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Media.Imaging;

namespace LightTranslate {
    public class EdgeReveal {
        public double Progress { get; private set; }
        int quiet;
        public void Tick(int milliseconds, bool near, bool locked, bool reduced) {
            int elapsed = Math.Max(0, milliseconds); bool visible = near || locked;
            quiet = visible ? 0 : Math.Min(10000, quiet + elapsed);
            bool reveal = visible || quiet < 1800;
            if (!visible && Progress == 0) return;
            if (reduced) { Progress = reveal ? 1 : 0; return; }
            double step = Math.Min(1, elapsed / 640.0);
            Progress = LocalStore.Clamp(Progress + (reveal ? step : -step), 0, 1);
        }
        public void Open() { Progress = 1; quiet = 0; }
        public void Reset() { Progress = 0; quiet = 1800; }
    }

    internal static class EdgeArt {
        static BitmapSource[] frames;
        internal static BitmapSource Frame(int index) {
            if (frames == null) {
                frames = new BitmapSource[8];
                try {
                    var sheet = new BitmapImage(); sheet.BeginInit(); sheet.CacheOption = BitmapCacheOption.OnLoad;
                    sheet.UriSource = new Uri(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Assets", "Reading", "edge-reveal.png"));
                    sheet.EndInit(); sheet.Freeze();
                    int w = sheet.PixelWidth / 4, h = sheet.PixelHeight / 2;
                    for (int i = 0; i < 8; i++) { var cell = new CroppedBitmap(sheet, new Int32Rect((i % 4) * w, (i / 4) * h, w, h)); cell.Freeze(); frames[i] = cell; }
                } catch (IOException) { } catch (NotSupportedException) { }
            }
            return frames[LocalStore.Clamp(index, 0, 7)];
        }
    }

    public class PetFrame { public string sheet; public int cell; }
    public class PetClip { public int frameMs = 42; public bool loop = true; public List<PetFrame> frames = new List<PetFrame>(); }
    public class PetManifest { public int width, height, columns, rows; public Dictionary<string, PetClip> clips = new Dictionary<string, PetClip>(); }

    internal sealed class PetAssets {
        internal static readonly PetAssets Shared = new PetAssets();
        readonly string folder = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Assets", "Whale");
        readonly Dictionary<string, BitmapSource> sheets = new Dictionary<string, BitmapSource>();
        readonly Dictionary<string, BitmapSource> frameCache = new Dictionary<string, BitmapSource>();
        readonly LinkedList<string> recent = new LinkedList<string>();
        readonly PetManifest manifest;
        internal bool Available { get; private set; }
        internal Dictionary<string, PetClip> Clips { get { return manifest.clips; } }
        internal int CachedSheetCount { get { return sheets.Count; } }
        PetAssets() {
            try {
                manifest = LocalStore.Json(1024 * 1024).Deserialize<PetManifest>(File.ReadAllText(Path.Combine(folder, "manifest.json")));
                if (manifest.width < 1 || manifest.height < 1 || manifest.columns < 1 || manifest.clips.Count != 16) throw new IOException("Invalid whale assets");
                Available = true;
            } catch { manifest = new PetManifest(); manifest.clips.Add("idle", new PetClip()); Available = false; }
        }
        internal BitmapSource Image(string action, int index) {
            PetClip clip; if (!Available || !Clips.TryGetValue(action, out clip) || clip.frames.Count == 0) return null;
            int clamped = LocalStore.Clamp(index, 0, clip.frames.Count - 1);
            var frame = clip.frames[clamped];
            string cacheKey = frame.sheet + ":" + frame.cell;
            BitmapSource cached;
            if (frameCache.TryGetValue(cacheKey, out cached) && sheets.ContainsKey(frame.sheet)) {
                recent.Remove(frame.sheet); recent.AddFirst(frame.sheet); return cached;
            }
            BitmapSource sheet;
            try {
                if (!sheets.TryGetValue(frame.sheet, out sheet)) {
                    var path = Path.GetFullPath(Path.Combine(folder, frame.sheet));
                    if (!path.StartsWith(folder + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) return null;
                    using (var stream = File.OpenRead(path)) { var bmp = new BitmapImage(); bmp.BeginInit(); bmp.CacheOption = BitmapCacheOption.OnLoad; bmp.StreamSource = stream; bmp.EndInit(); bmp.Freeze(); sheet = bmp; }
                    sheets[frame.sheet] = sheet;
                }
                recent.Remove(frame.sheet); recent.AddFirst(frame.sheet);
                while (recent.Count > 4) {
                    string last = recent.Last.Value; recent.RemoveLast(); sheets.Remove(last);
                    var stale = new List<string>(); foreach (var k in frameCache.Keys) if (k.StartsWith(last + ":", StringComparison.Ordinal)) stale.Add(k);
                    foreach (var k in stale) frameCache.Remove(k);
                }
                var crop = new CroppedBitmap(sheet, new Int32Rect((frame.cell % manifest.columns) * manifest.width, (frame.cell / manifest.columns) * manifest.height, manifest.width, manifest.height));
                crop.Freeze(); frameCache[cacheKey] = crop; return crop;
            } catch { return null; }
        }
    }

    public class PetAnimation {
        readonly Dictionary<string, PetClip> clips;
        string basis = "idle", overlay; int elapsed, remaining; bool reduced;
        public string ActiveClip { get { return overlay ?? basis; } }
        public string BaseClip { get { return basis; } }
        public bool HasOverlay { get { return overlay != null; } }
        public int Index { get; private set; }
        public bool ReducedMotion { get { return reduced; } set { reduced = value; if (value) Index = 0; } }
        public PetAnimation() : this(PetAssets.Shared.Clips) { }
        internal PetAnimation(Dictionary<string, PetClip> available) { clips = available; }
        public void SetBase(string clip) { if (!clips.ContainsKey(clip)) clip = "idle"; if (basis == clip) return; basis = clip; if (overlay == null) Reset(); }
        public void Play(string clip, int holdMs) { PetClip a; if (!clips.TryGetValue(clip, out a)) return; overlay = clip; remaining = holdMs > 0 ? holdMs : a.frameMs * Math.Max(1, a.frames.Count); Reset(); }
        public void ClearOverlay() { if (overlay == null) return; overlay = null; remaining = 0; Reset(); }
        void Reset() { elapsed = 0; Index = 0; }
        public void Tick(int deltaMs) {
            if (deltaMs < 0) return;
            if (overlay != null && remaining != int.MaxValue) { remaining -= deltaMs; if (remaining <= 0) { ClearOverlay(); return; } }
            PetClip clip; if (reduced || !clips.TryGetValue(ActiveClip, out clip) || clip.frames.Count == 0) { Index = 0; return; }
            int count = clip.frames.Count; elapsed = (int)Math.Min(int.MaxValue, (long)elapsed + deltaMs);
            int idx = elapsed / Math.Max(1, clip.frameMs);
            Index = clip.loop ? idx % count : Math.Min(count - 1, idx);
            if (clip.loop && elapsed > clip.frameMs * count) elapsed %= clip.frameMs * count;
        }
    }
}
