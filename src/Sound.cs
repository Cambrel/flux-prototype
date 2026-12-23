using System;
using System.Linq;
using UnityEngine;

namespace FluxPrototype
{
    /// Every sound is synthesised at load: punches, tether slices.
    sealed class Sound
    {
        const int SR = 44100;
        readonly AudioSource[] _src = new AudioSource[12]; int _n;
        readonly AudioClip[] _punch = new AudioClip[3], _slice = new AudioClip[4]; readonly AudioClip _pair, _miss;
        public float volume = 0.7f;

        public Sound(GameObject host)
        {
            var group = Resources.FindObjectsOfTypeAll<NoteCutSoundEffect>().Select(x => x.GetComponent<AudioSource>()).FirstOrDefault(x => x && x.outputAudioMixerGroup)?.outputAudioMixerGroup;
            for (int i = 0; i < _src.Length; i++)
            {
                var s = host.AddComponent<AudioSource>(); s.playOnAwake = false; s.spatialBlend = 0; s.outputAudioMixerGroup = group; s.priority = 40; _src[i] = s;
            }
            for (int i = 0; i < _punch.Length; i++) { int k = i; _punch[i] = Make("punch" + i, 0.26f, (t, r) => Punch(t, r, 1f + k * 0.06f)); }
            for (int i = 0; i < _slice.Length; i++) { int k = i; _slice[i] = Make("slice" + i, 0.30f, (t, r) => Slice(t, r, 1f + k * 0.09f)); }
            _pair = Make("pair", 0.42f, (t, r) => 0.85f * Punch(t, r, 0.72f) + 0.35f * Slice(t, r, 0.7f));
            _miss = Make("miss", 0.2f, (t, r) => 0.35f * Mathf.Sin(6.283f * (150 - 260 * t) * t) * Mathf.Exp(-t * 18));
        }

        // ---- the intro is one finished recording (intro/sound.py), 16 bit stereo wav inside the mod
        AudioSource _introSrc; AudioClip _introClip;
        public void PlayIntro()
        {
            byte[] b; using (var st = typeof(Sound).Assembly.GetManifestResourceStream("FluxPrototype.intro.wav")) { b = new byte[st.Length]; int at = 0, n; while (at < b.Length && (n = st.Read(b, at, b.Length - at)) > 0) at += n; }
            var d = new float[(b.Length - 44) / 2]; for (int i = 0; i < d.Length; i++) d[i] = (short)(b[44 + i * 2] | b[45 + i * 2] << 8) / 32768f;
            _introClip = AudioClip.Create("flux_intro", d.Length / 2, 2, BitConverter.ToInt32(b, 24), false); _introClip.SetData(d, 0);
            _introSrc = _src[0].gameObject.AddComponent<AudioSource>(); _introSrc.playOnAwake = false; _introSrc.spatialBlend = 0; _introSrc.outputAudioMixerGroup = _src[0].outputAudioMixerGroup; _introSrc.priority = 30; _introSrc.volume = Mathf.Clamp01(0.85f * volume); _introSrc.clip = _introClip; _introSrc.Play();
        }
        public void HoldIntro(bool hold) { if (!_introSrc) return; if (hold) _introSrc.Pause(); else _introSrc.UnPause(); }

        static AudioClip Make(string name, float len, Func<float, System.Random, float> f)
        {
            int n = (int)(len * SR); var d = new float[n]; var r = new System.Random(name.GetHashCode()); float peak = 1e-4f;
            for (int i = 0; i < n; i++) { float t = i / (float)SR; d[i] = f(t, r) * Mathf.Clamp01((len - t) * 60f); peak = Mathf.Max(peak, Mathf.Abs(d[i])); }
            float g = 0.88f / peak; for (int i = 0; i < n; i++) d[i] = (float)Math.Tanh(d[i] * g * 1.25f) * 0.86f;
            var c = AudioClip.Create("flux_" + name, n, 1, SR, false); c.SetData(d, 0); return c;
        }
        static float W(System.Random r) => (float)r.NextDouble() * 2 - 1;
        static float Saw(float p) => 2 * (p - Mathf.Floor(p + 0.5f));

        static float Punch(float t, System.Random r, float k)
        {
            float body = Mathf.Sin(6.283f * k * (54 * t + 150f / 26f * (1 - Mathf.Exp(-26 * t)))) * Mathf.Exp(-t * 15);          // 200 -> 54 Hz drop
            float click = W(r) * Mathf.Exp(-t * 210) * 0.8f, zap = Saw(k * (420 * t + 2600f / 55f * (1 - Mathf.Exp(-55 * t)))) * Mathf.Exp(-t * 30) * 0.34f;
            float crackle = (r.NextDouble() < 0.05 ? W(r) : 0) * Mathf.Exp(-t * 14) * 0.5f;
            return body + click + zap + crackle;
        }
        static float Slice(float t, System.Random r, float k)
        {
            float env = Mathf.Min(1, t * 260) * Mathf.Exp(-t * 15), f = k * (900 * t + 2200f / 20f * (1 - Mathf.Exp(-20 * t)));
            float buzz = Saw(f) * 0.36f + Saw(f * 1.007f) * 0.36f, am = 0.62f + 0.38f * Mathf.Sin(6.283f * 118 * t), air = W(r) * Mathf.Exp(-t * 26) * 0.55f;
            return (buzz * am + air + 0.45f * Mathf.Sin(6.283f * k * 95 * t) * Mathf.Exp(-t * 9)) * env;
        }

        void Play(AudioClip c, float vol, float pan, float pitch = 1f, float delay = 0)
        {
            var s = _src[_n]; _n = (_n + 1) % _src.Length; s.Stop(); s.clip = c; s.volume = Mathf.Clamp01(vol * volume); s.panStereo = pan; s.pitch = pitch;
            if (delay > 0.004f) s.PlayDelayed(delay); else s.Play();
        }
        public void Punched(bool left, float q, float early) => Play(_punch[UnityEngine.Random.Range(0, _punch.Length)], 0.55f + 0.3f * q, left ? -0.28f : 0.28f, left ? 0.95f : 1.05f, early);
        public void Sliced(int step, float early) => Play(_slice[step % _slice.Length], 0.62f, 0, 1f, early);
        public void Paired(float early) => Play(_pair, 0.85f, 0, 1f, early);
        public void Missed() => Play(_miss, 0.30f, 0);

        public void Dispose() { if (_introClip) UnityEngine.Object.Destroy(_introClip); foreach (var c in _punch.Concat(_slice).Concat(new[] { _pair, _miss })) UnityEngine.Object.Destroy(c); }
    }
}
