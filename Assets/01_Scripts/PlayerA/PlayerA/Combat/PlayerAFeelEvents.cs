using UnityEngine;

// 애니메이션 클립의 Animation Event OnFeel(문자열)을 받아, 지금 진행 중인 행동에게 같은 이름의 게임필 큐를 내라고 전달한다.
// 행동(공격, 대시, 패링, 스킬)은 동시에 하나만 진행되므로 각 행동은 자기가 진행 중일 때만 반응한다.
// 사용: 클립의 원하는 프레임에 Animation Event를 찍고 함수를 OnFeel, 문자열 인자에 이벤트 이름을 넣는다.
//       게임필 큐에서 "애니메이션 이벤트로 발동"을 켜고 같은 이벤트 이름을 적는다.
public class PlayerAFeelEvents : MonoBehaviour
{
    [Header("References (필수)")]
    [Tooltip("Animation Event를 받는 곳 (Animator와 같은 오브젝트)")]
    [SerializeField] private PlayerAAnimController _animController;

    [Header("References (비우면 그 행동의 이벤트 큐는 나오지 않는다)")]
    [SerializeField] private PlayerAAttack _attack;
    [SerializeField] private PlayerADodge _dodge;
    [SerializeField] private PlayerAParry _parry;
    [SerializeField] private PlayerASkill _skill;

    // 스킬 칸이 연결돼 있는지 (스킬의 이벤트 큐가 나오려면 연결돼 있어야 한다. PlayerASkill이 시작할 때 검사한다)
    public bool ForwardsToSkill => _skill != null;

    private void Awake()
    {
        if (_animController == null)
        {
            Debug.LogError("PlayerAFeelEvents에 PlayerAAnimController를 연결해주세요.", this);
            enabled = false;
        }
    }

    private void OnEnable()
    {
        _animController.FeelEventRequested += Forward;
    }

    private void OnDisable()
    {
        if (_animController != null)
            _animController.FeelEventRequested -= Forward;
    }

    private void Forward(string eventName)
    {
        if (_attack != null)
            _attack.PlayFeelEvent(eventName);

        if (_dodge != null)
            _dodge.PlayFeelEvent(eventName);

        if (_parry != null)
            _parry.PlayFeelEvent(eventName);

        if (_skill != null)
            _skill.PlayFeelEvent(eventName);
    }
}
