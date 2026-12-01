using UnityEngine;
using UnityEngine.Video;

// 컷신 영상을 화면 전체에 덮어 재생한다. "영상 동안 게임 멈춤"을 켜면 영상이 도는 동안 인게임이 멈추고, 끄면 스킬이 그대로 진행된다. 영상이 끝나면 저절로 꺼진다.
// 영상 슬롯(Clip)이 비어 있으면 아무 일도 하지 않는다. 스킬이 중간에 끊기면 영상도 바로 끈다.
[CreateAssetMenu(fileName = "CutsceneVideo", menuName = "PlayerA/Skill Effect/Cutscene Video")]
public class CutsceneVideoEffect : SkillEffect
{
    [Label("영상", "재생할 컷신 영상. 비어 있으면 아무 일도 하지 않는다")]
    [SerializeField] private VideoClip _clip;

    [Label("페이드 시간(초)", "영상이 나타나고 사라질 때 걸리는 시간. 0이면 바로 켜지고 꺼진다")]
    [SerializeField, Min(0f)] private float _fadeSeconds = 0.15f;

    [Label("소리 볼륨", "영상 소리 크기 (0~1)")]
    [SerializeField, Range(0f, 1f)] private float _volume = 1f;

    [Label("영상 동안 게임 멈춤", "켜면 영상이 재생되는 동안 인게임(캐릭터, 적, 이펙트, 스킬 카메라)이 멈추고 영상이 끝나면 이어진다. 끄면 영상 뒤에서 게임이 계속 진행된다")]
    [SerializeField] private bool _pauseGame = true;

    [Label("멈추기 전 흐르는 시간(초)", "영상은 바로 화면을 덮지만, 게임은 이 시간만큼 영상 뒤에서 먼저 진행된 뒤에 멈춘다. 영상이 끝났을 때 이미 총을 들고 이펙트가 나오는 중인 상태로 이어지게 할 때 쓴다. 0이면 영상이 시작하자마자 멈춘다. '영상 동안 게임 멈춤'이 켜져 있을 때만 쓴다")]
    [SerializeField, Min(0f)] private float _pauseDelay = 0f;

    [Label("불투명도", "영상 전체의 불투명도. 1이면 완전 불투명, 낮추면 영상 뒤의 게임 화면이 비친다 (반투명 컷신)")]
    [SerializeField, Range(0f, 1f)] private float _opacity = 1f;

    [Label("검은 배경", "켜면 영상 뒤에 검은 배경을 깐다. 반투명 컷신처럼 게임 화면을 비치게 하려면 끈다")]
    [SerializeField] private bool _blackBackdrop = true;

    [Label("스킬이 끝나면 같이 끄기", "켜면 스킬이 정상적으로 끝나는 순간 영상이 남아 있어도 끈다. 끄면 영상이 끝까지 재생된다 (스킬이 중간에 끊기면 어느 쪽이든 바로 끈다)")]
    [SerializeField] private bool _stopWhenSkillEnds = false;

    public override void Execute(SkillContext context)
    {
        if (_clip == null)
            return;

        // 영상 소리는 AudioListener를 거치지 않으므로 설정 창의 볼륨을 직접 곱한다
        CutsceneVideoPlayer.Play(_clip, _fadeSeconds, _volume * GameSettings.MasterVolume * GameSettings.SfxVolume, _pauseGame, _pauseDelay, _opacity, _blackBackdrop);

        context.OnEnd(this, interrupted =>
        {
            if (interrupted || _stopWhenSkillEnds)
                CutsceneVideoPlayer.Stop();
        });
    }
}
