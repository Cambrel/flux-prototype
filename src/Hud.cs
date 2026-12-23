using BeatSaberMarkupLanguage;
using TMPro;
using UnityEngine;

namespace FluxPrototype
{
    /// Two quiet numbers beside the tunnel and one line of help when it is needed.
    sealed class Hud
    {
        readonly TextMeshPro _combo, _comboL, _score, _rank, _msg; readonly Transform _root;
        float _pop, _msgT, _msgLen; int _lastCombo = -1, _lastScore = -1, _lastRank = -1; public bool hidden;

        public Hud(Transform parent)
        {
            _root = new GameObject("FluxHud").transform; _root.SetParent(parent, false);
            _combo = Make("combo", new Vector3(-5.6f, -0.10f, 11f), 17f, FontStyles.Normal); _comboL = Make("comboL", new Vector3(-5.6f, 0.95f, 11f), 6f, FontStyles.Normal); _comboL.text = "COMBO"; _comboL.alpha = 0.7f;
            _score = Make("score", new Vector3(6.1f, -0.10f, 11f), 12f, FontStyles.Normal); _rank = Make("rank", new Vector3(6.1f, 0.95f, 11f), 6f, FontStyles.Normal); _rank.alpha = 0.7f;
            _msg = Make("msg", new Vector3(0, -3.1f, 10f), 8f, FontStyles.Normal); _msg.alpha = 0; _msg.lineSpacing = -22;
        }
        TextMeshPro Make(string n, Vector3 p, float size, FontStyles st)
        {
            var go = new GameObject("Flux_" + n); go.transform.SetParent(_root, false); go.transform.localPosition = p;
            var t = go.AddComponent<TextMeshPro>(); t.font = BeatSaberUI.MainTextFont; t.fontSize = size; t.fontStyle = st; t.alignment = TextAlignmentOptions.Center; t.enableWordWrapping = false; t.rectTransform.sizeDelta = new Vector2(12, 3);
            t.color = Color.white; t.text = ""; t.sortingOrder = -20 + Gfx.Lift; return t;
        }
        public float Height { set { _root.localPosition = new Vector3(0, value, 0); } }
        public void Say(string s, float len, Color c) { _msg.text = s; _msgT = 0; _msgLen = len; _msg.color = c; }

        public void Tick(int combo, int score, float ratio, int mult, float dt)
        {
            if (combo != _lastCombo) { _combo.text = combo > 0 ? combo.ToString() : ""; _comboL.enabled = combo > 0; if (combo > _lastCombo) _pop = 1; _lastCombo = combo; }
            if (score != _lastScore) { _score.text = score.ToString("N0").Replace(',', ' ').Replace('\u00a0', ' '); _lastScore = score; }
            int rk = Mathf.RoundToInt(ratio * 1000f) * 10 + mult; if (rk != _lastRank) { _lastRank = rk; _rank.text = (ratio * 100f).ToString("0.0") + " %   x" + mult; }
            _pop *= Mathf.Exp(-dt * 12); _combo.transform.localScale = Vector3.one * (1 + 0.10f * _pop);
            _msgT += dt; float al = _msgLen <= 0 ? 0 : Mathf.Clamp01(_msgT * 5) * Mathf.Clamp01((_msgLen - _msgT) * 3); if (al != _msg.alpha) _msg.alpha = al;
            if (_root.gameObject.activeSelf == hidden) _root.gameObject.SetActive(!hidden);
        }
    }
}
