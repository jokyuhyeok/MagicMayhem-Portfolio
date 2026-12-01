using System.Collections.Generic;
using UnityEngine;

// 플로팅 데미지 숫자를 풀링해서 띄우는 매니저. 씬에 따로 둘 필요 없이 첫 호출 때 자동으로 만들어진다.
// 기본은 한 발씩 따로 숫자를 띄우고, 지속 피해(도트)만 대상 하나당 숫자 하나로 합쳐 보여 준다.
public class FloatingDamageManager : MonoBehaviour
{
    private static FloatingDamageManager s_instance;

    private readonly Stack<FloatingDamageText> _pool = new Stack<FloatingDamageText>();
    // 합쳐 보이는 중인 도트 숫자 (대상별)
    // 같은 대상이라도 도트 채널이 다르면 숫자를 따로 둔다
    private readonly Dictionary<MergeKey, FloatingDamageText> _merged = new Dictionary<MergeKey, FloatingDamageText>();
    // 대상이 마지막으로 띄운 숫자 (처치 연출을 붙일 숫자)
    private readonly Dictionary<Transform, FloatingDamageText> _latest = new Dictionary<Transform, FloatingDamageText>();
    // 대상이 마지막으로 면역 문구를 띄운 시각 (연사 중 문구가 쌓이지 않게)
    private readonly Dictionary<Transform, float> _lastImmune = new Dictionary<Transform, float>();
    private FloatingDamageSettings _settings;

    private readonly struct MergeKey : System.IEquatable<MergeKey>
    {
        public readonly Transform Target;
        public readonly int Channel;

        public MergeKey(Transform target, int channel)
        {
            Target = target;
            Channel = channel;
        }

        public bool Equals(MergeKey other) => Target == other.Target && Channel == other.Channel;

        public override bool Equals(object obj) => obj is MergeKey other && Equals(other);

        public override int GetHashCode() => (Target != null ? Target.GetHashCode() : 0) * 397 ^ Channel;
    }

    // merge가 켜지면 같은 대상의 숫자에 합치고, 꺼지면 숫자를 따로 띄운다
    public static void Hit(Transform target, Vector3 point, float amount, DamageElement element, DamageHitFlags flags,
        bool merge, int channel = 0, bool hasDamageQuality = false, float damageQuality = 0.5f)
    {
        if (!Application.isPlaying || amount <= 0f)
            return;

        GetInstance().HitInternal(target, point, amount, element, flags, merge, channel, hasDamageQuality, damageQuality);
    }

    public static void Immune(Transform target, Vector3 point)
    {
        if (!Application.isPlaying)
            return;

        GetInstance().ImmuneInternal(target, point);
    }

    public static void Kill(Transform target)
    {
        if (!Application.isPlaying || target == null)
            return;

        GetInstance().KillInternal(target);
    }

    private static FloatingDamageManager GetInstance()
    {
        if (s_instance == null)
        {
            GameObject go = new GameObject("FloatingDamageManager");
            s_instance = go.AddComponent<FloatingDamageManager>();
        }

        return s_instance;
    }

    private void Awake()
    {
        _settings = Resources.Load<FloatingDamageSettings>(FloatingDamageSettings.ResourceName);

        if (_settings == null)
            _settings = ScriptableObject.CreateInstance<FloatingDamageSettings>();
    }

    private void HitInternal(Transform target, Vector3 point, float amount, DamageElement element,
        DamageHitFlags flags, bool merge, int channel, bool hasDamageQuality, float damageQuality)
    {
        FloatingDamageText text = merge ? GetMergedText(target, point, channel) : CreateSingleText(target, point);

        text.AddHit(amount, element, flags, hasDamageQuality, damageQuality);

        if (target != null)
            _latest[target] = text;

        if ((flags & DamageHitFlags.Burst) != 0)
            PlayFeel(_settings.BurstFeel);
        else if ((flags & DamageHitFlags.Critical) != 0 || amount >= _settings.BigHitDamage)
            PlayFeel(_settings.BigHitFeel);
    }

    // 대상 머리 위에서 대상을 따라다니는 숫자. 이미 있으면 그 숫자에 합친다
    private FloatingDamageText GetMergedText(Transform target, Vector3 point, int channel)
    {
        FloatingDamageText text = null;
        MergeKey key = new MergeKey(target, channel);

        if (target != null)
            _merged.TryGetValue(key, out text);

        if (text != null)
            return text;

        // 채널이 다른 숫자는 서로 겹치지 않게 숫자 한 줄 높이만큼 위로 쌓는다
        Vector3 anchor = GetHeadAnchor(target, point);
        anchor += Vector3.up * (GetTextWorldHeight(Camera.main, anchor) * channel);

        text = GetText();
        text.Begin(_settings, target, true, false, anchor, Release);

        if (target != null)
            _merged[key] = text;

        return text;
    }

    // 대상 주변에 가만히 놓이는 숫자. 연사해도 겹치지 않게 처음 놓을 때만 무작위로 흩는다
    private FloatingDamageText CreateSingleText(Transform target, Vector3 point)
    {
        Vector3 anchor = GetAroundAnchor(target, point);

        FloatingDamageText text = GetText();
        text.Begin(_settings, target, false, true, anchor, Release);
        return text;
    }

    // 대상 몸을 가리지 않도록 몸통 옆 바깥쪽 아무 데나(좌우 중 한쪽, 높이도 제각각) 숫자를 놓는다. 대상이 없으면 명중 지점 근처
    private Vector3 GetAroundAnchor(Transform target, Vector3 point)
    {
        if (target == null)
            return point + GetScatter();

        Bounds bounds;
        Collider collider = target.GetComponentInChildren<Collider>();

        if (collider != null)
            bounds = collider.bounds;
        else
        {
            Renderer renderer = target.GetComponentInChildren<Renderer>();

            if (renderer == null)
                return point + GetScatter();

            bounds = renderer.bounds;
        }

        Camera cam = Camera.main;
        Vector3 right = cam != null ? cam.transform.right : Vector3.right;
        float side = Random.value < 0.5f ? -1f : 1f;
        // 숫자는 화면에서 같은 크기로 보이므로, 흩는 간격도 그 숫자 한 글자 높이(월드 길이)를 단위로 잡는다
        float unit = GetTextWorldHeight(cam, bounds.center);
        float halfWidth = Mathf.Max(bounds.extents.x, bounds.extents.z);
        float distance = halfWidth + unit * Random.Range(0.4f, 1.3f) * (_settings.SingleSpread / 0.25f);
        float height = Mathf.Lerp(bounds.center.y, bounds.max.y + unit * 0.5f, Random.value);

        Vector3 anchor = new Vector3(bounds.center.x, height, bounds.center.z) + right * side * distance;
        return anchor;
    }

    private float GetTextWorldHeight(Camera cam, Vector3 position)
    {
        if (cam == null)
            return 0.3f;

        float distance = Mathf.Max(0.5f, Vector3.Dot(position - cam.transform.position, cam.transform.forward));
        return 2f * distance * Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad) * _settings.ScreenHeightFraction * 1.5f;
    }

    private Vector3 GetScatter()
    {
        float spread = _settings.SingleSpread;
        Camera cam = Camera.main;
        Vector3 right = cam != null ? cam.transform.right : Vector3.right;

        return right * Random.Range(-spread, spread) + Vector3.up * Random.Range(0f, spread);
    }

    private void ImmuneInternal(Transform target, Vector3 point)
    {
        float now = Time.unscaledTime;

        if (target != null)
        {
            if (_lastImmune.TryGetValue(target, out float last) && now - last < _settings.ImmuneInterval)
                return;

            _lastImmune[target] = now;
        }

        FloatingDamageText text = CreateSingleText(target, point);
        text.ShowText(_settings.ImmuneLabel, _settings.ImmuneColor);
    }

    private void KillInternal(Transform target)
    {
        if (!_latest.TryGetValue(target, out FloatingDamageText text) || text == null || !text.gameObject.activeSelf)
            return;

        text.MarkKill();
        PlayFeel(_settings.KillFeel);
    }

    private static void PlayFeel(GameFeelProfile profile)
    {
        if (profile != null)
            GameFeel.Play(profile);
    }

    // 숫자가 놓일 자리: 대상 머리 꼭대기 위. 대상이 없으면 명중 지점
    private Vector3 GetHeadAnchor(Transform target, Vector3 point)
    {
        if (target == null)
            return point;

        Vector3 up = Vector3.up * _settings.HeadOffset;
        Collider collider = target.GetComponentInChildren<Collider>();

        if (collider != null)
        {
            Bounds bounds = collider.bounds;
            return new Vector3(bounds.center.x, bounds.max.y, bounds.center.z) + up;
        }

        Renderer renderer = target.GetComponentInChildren<Renderer>();

        if (renderer != null)
        {
            Bounds bounds = renderer.bounds;
            return new Vector3(bounds.center.x, bounds.max.y, bounds.center.z) + up;
        }

        return target.position + Vector3.up * 1.5f + up;
    }

    private FloatingDamageText GetText()
    {
        if (_pool.Count > 0)
            return _pool.Pop();

        GameObject go = new GameObject("FloatingDamageText");
        go.transform.SetParent(transform, false);
        return go.AddComponent<FloatingDamageText>();
    }

    private void Release(FloatingDamageText text)
    {
        Transform key = text.Key;

        if (key != null)
        {
            foreach (KeyValuePair<MergeKey, FloatingDamageText> pair in _merged)
            {
                if (pair.Value != text)
                    continue;

                _merged.Remove(pair.Key);
                break;
            }

            if (_latest.TryGetValue(key, out FloatingDamageText latest) && latest == text)
                _latest.Remove(key);
        }

        text.gameObject.SetActive(false);
        _pool.Push(text);
    }
}
