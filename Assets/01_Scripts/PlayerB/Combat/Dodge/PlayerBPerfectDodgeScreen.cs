using UnityEngine;
using UnityEngine.Rendering;

// 극한 회피 화면 표시 (채도·비네트). PlayerBPerfectDodge가 new로 만들어 들고 있는다
// 전역 Volume 하나를 처음 쓸 때 만들고, 세기(weight)를 매 프레임 단계에 맞춰 정한다 (1 = 데이터의 채도·비네트 그대로)
// 시간은 모두 실제 시간 (슬로우와 상관없이 같은 빠르기로 바뀐다)
public class PlayerBPerfectDodgeScreen
{
    private const float FadeIn = 0.1f;     // 회피 구간에서 최대까지 켜지는 시간(초)
    private const float FadeOut = 0.2f;    // 끝났을 때 남은 표시가 사라지는 시간(초)
    private const float Priority = 100f;   // Volume 우선순위 (씬 기본 Volume보다 높게)

    // 지금 단계 (세기를 정하는 방식이 다르다)
    public enum Phase
    {
        Off,     // 끝났거나 강화 공격이 맞았다 → 빠르게 0
        Dodge,   // 회피 구간 → 최대로
        Window,  // 유효 시간 → 남은 시간 비율만큼 (끝에 가까워질수록 0)
        Counter  // 강화 공격 → 시작할 때 세기에서 맞는 순간 0
    }

    private Volume _volume;          // 화면 표시 (처음 쓸 때 만든다)
    private float _counterStartTime; // 강화 공격을 시작한 실제 시각
    private float _counterFadeTime;  // 시작부터 맞을 때까지 걸릴 시간(초)
    private float _counterFadeFrom;  // 강화 공격을 시작할 때의 세기

    // --------------------- PlayerBPerfectDodge가 부르는 함수 ------------------------------

    // 극한 회피 성공: 표시할 후처리 프로필을 정한다 (Volume이 없으면 만든다). profile이 비어 있으면 아무것도 안 한다
    public void Begin(VolumeProfile profile)
    {
        if (profile == null) return;

        if (_volume == null)
        {
            GameObject go = new GameObject("PlayerB_PerfectDodgeScreen");
            _volume = go.AddComponent<Volume>();
            _volume.isGlobal = true;
            _volume.priority = Priority;
            _volume.weight = 0f;
        }

        _volume.sharedProfile = profile;
    }

    // 강화 공격 시작: 지금 세기에서 timeToHit초 뒤 0이 되게 기록한다
    public void BeginCounter(float timeToHit)
    {
        _counterStartTime = Time.unscaledTime;
        _counterFadeTime = timeToHit;
        _counterFadeFrom = _volume != null ? _volume.weight : 0f;
    }

    // 매 프레임: 단계에 맞춰 세기를 정한다. windowRatio = 유효 시간 남은 비율 (1 → 0)
    public void Tick(Phase phase, float windowRatio)
    {
        if (_volume == null) return;

        float weight = _volume.weight;
        float deltaTime = Time.unscaledDeltaTime;

        if (phase == Phase.Off)
        {
            weight = Mathf.MoveTowards(weight, 0f, deltaTime / FadeOut);
        }
        else if (phase == Phase.Counter)
        {
            float t = _counterFadeTime > 0f ? (Time.unscaledTime - _counterStartTime) / _counterFadeTime : 1f;
            weight = _counterFadeFrom * (1f - Mathf.Clamp01(t));
        }
        else if (phase == Phase.Dodge)
        {
            weight = Mathf.MoveTowards(weight, 1f, deltaTime / FadeIn);
        }
        else
        {
            weight = Mathf.Min(weight, Mathf.Clamp01(windowRatio));
        }

        _volume.weight = weight;
        _volume.enabled = weight > 0.001f;
    }

    // 바로 끈다 (B가 꺼질 때)
    public void Clear()
    {
        if (_volume == null) return;

        _volume.weight = 0f;
        _volume.enabled = false;
    }

    // Volume 오브젝트를 지운다 (B가 파괴될 때)
    public void Destroy()
    {
        if (_volume != null) Object.Destroy(_volume.gameObject);

        _volume = null;
    }

    // 스킬을 시작해서 첫 범위 타격(베기가 맞는 순간)까지 걸리는 시간(초). 조각 길이로 계산한다 (B는 실제 시간)
    public static float EstimateTimeToHit(PlayerBSkillData skill)
    {
        if (skill == null || skill.Pieces == null) return 0f;

        float time = 0f;

        for (int i = 0; i < skill.Pieces.Length; i++)
        {
            PlayerBMotionPiece piece = skill.Pieces[i];

            if (piece.Clip == null || piece.Speed <= 0f) continue;

            // 속도 곡선이 있는 조각도 맞게 조각이 계산한다
            if (piece.AreaHits != null && piece.AreaHits.Length > 0)
            {
                return time + piece.GetTimeAt(piece.AreaHits[0].At);
            }

            time += piece.GetDuration();
        }

        return time;
    }
}
