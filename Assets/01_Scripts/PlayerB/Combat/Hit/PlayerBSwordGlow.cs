using UnityEngine;

// 칼 빛 (칼날 가운데에 붙는 점 조명). 쓰는 쪽이 new로 만들어 들고 있는다 (지금은 극한 회피 유효 시간 표시)
// 처음 켤 때 칼날 뼈 아래에 조명을 만들고, 켜져 있는 동안 실제 시간으로 깜빡인다
public class PlayerBSwordGlow
{
    private const float PulseSpeed = 12f; // 깜빡이는 빠르기

    private readonly PlayerBSwordHitbox _hitbox; // 칼날 뼈와 가운데 위치를 읽는다
    private Light _light;                        // 칼 빛 (처음 켤 때 만든다)

    public PlayerBSwordGlow(PlayerBSwordHitbox hitbox)
    {
        _hitbox = hitbox;
    }

    // 켜고 끈다 (칼 판정이 없으면 아무것도 안 한다)
    public void SetOn(bool on)
    {
        if (on && _light == null) Create();
        if (_light != null) _light.enabled = on;
    }

    // 켜져 있으면 색·거리를 맞추고 세기를 깜빡인다 (매 프레임)
    public void Tick(Color color, float intensity, float range)
    {
        if (_light == null || !_light.enabled) return;

        float pulse = 0.7f + 0.3f * Mathf.Sin(Time.unscaledTime * PulseSpeed);
        _light.color = color;
        _light.range = range;
        _light.intensity = intensity * pulse;
    }

    private void Create()
    {
        if (_hitbox == null || _hitbox.Blade == null) return;

        GameObject go = new GameObject("SwordGlow");
        go.transform.SetParent(_hitbox.Blade, false);
        go.transform.localPosition = _hitbox.BladeCenter;

        _light = go.AddComponent<Light>();
        _light.type = LightType.Point;
        _light.shadows = LightShadows.None;
        _light.enabled = false;
    }
}
