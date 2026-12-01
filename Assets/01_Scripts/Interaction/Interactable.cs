using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

// 플레이어가 범위 안에서 상호작용 키를 눌러 쓰는 대상(NPC, 웨이브 시작 장치 등)의 공통 부분
// 범위가 겹쳐도 키 한 번에 하나만 반응하도록, 범위 안 대상 중 플레이어와 가장 가까운 하나만 반응함
[RequireComponent(typeof(Collider))]
public abstract class Interactable : MonoBehaviour
{
    private static readonly List<Interactable> s_inRange = new();

    [SerializeField] private LayerMask _playerLayer;
    [SerializeField] private Key _interactKey = Key.F;
    [SerializeField] private GameObject _prompt; // 상호작용할 수 있을 때만 보이는 안내. 없어도 됨

    private Transform _player;
    private bool _promptCreated;

    // 대화처럼 상호작용 키를 대신 쓰는 쪽이 켜 두면, 그동안 모든 상호작용이 키를 받지 않음. 끝나면 반드시 꺼야 함
    public static bool Busy { get; set; }

    public bool HasInteractionFocus { get; private set; }

    // 지금 상호작용할 일이 있는지. false면 안내도 숨기고 키도 받지 않음
    protected abstract bool CanInteract { get; }

    protected abstract void Interact();

    // 화면 안내에 쓸 문구 ("결계 열기" 등). 비어 있지 않고 _prompt를 연결하지 않았으면 처음 상호작용할 수 있게 될 때
    // "[키] 문구" 안내(Resources/InteractionPrompt)를 만들어 _prompt로 쓴다
    protected virtual string PromptText => null;

    // 화면 안내를 붙일 월드 위치. 기본은 플레이어 가슴 높이 (안내는 그 오른쪽에 뜬다)
    protected virtual Vector3 PromptAnchor
    {
        get
        {
            if (_player == null)
            {
                return transform.position + Vector3.up * 2f;
            }

            // 캐릭터 기준점이 몸 가운데라서 몸 콜라이더 꼭대기에서 내린 가슴 높이를 쓴다
            return _player.TryGetComponent(out Collider body)
                ? new Vector3(_player.position.x, body.bounds.max.y - 0.9f, _player.position.z)
                : _player.position + Vector3.up * 0.1f;
        }
    }

    // 범위 안에 들어온 플레이어 (없으면 null)
    protected Transform Player => _player;

    // 도메인 리로드를 꺼도 이전 플레이의 목록이 남지 않게 함
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetInRange()
    {
        s_inRange.Clear();
        Busy = false;
    }

    private void OnTriggerEnter(Collider other)
    {
        if ((_playerLayer.value & (1 << other.gameObject.layer)) == 0)
        {
            return;
        }

        _player = other.transform;
        if (!s_inRange.Contains(this))
        {
            s_inRange.Add(this);
        }
    }

    private void OnTriggerExit(Collider other)
    {
        if (other.transform == _player)
        {
            Leave();
        }
    }

    private void OnDisable()
    {
        Leave();
    }

    private void Update()
    {
        bool focused = IsReady && !IsUiOpen() && FindNearest() == this;
        HasInteractionFocus = focused;
        if (focused && _prompt == null && !_promptCreated)
        {
            CreatePrompt();
        }
        if (_prompt != null && _prompt.activeSelf != focused)
        {
            _prompt.SetActive(focused);
        }

        if (focused && _interactKey != Key.None && Keyboard.current != null && Keyboard.current[_interactKey].wasPressedThisFrame)
        {
            Interact();
        }
    }

    // 캐릭터 교체로 꺼진 캐릭터는 OnTriggerExit가 오지 않으므로 켜져 있는지도 함께 봄
    private bool IsReady => _player != null && _player.gameObject.activeInHierarchy && CanInteract;

    // 대화 중이거나 보상 창, 스킬 창이 떠 있는 동안에는 상호작용하지 않음
    private static bool IsUiOpen()
    {
        return Busy || PlayerTime.RewardPaused || (CursorManager.Instance != null && CursorManager.Instance.IsUiOpen);
    }

    private static Interactable FindNearest()
    {
        Interactable nearest = null;
        float nearestSqr = float.MaxValue;
        foreach (Interactable candidate in s_inRange)
        {
            if (!candidate.IsReady)
            {
                continue;
            }

            float sqr = (candidate.transform.position - candidate._player.position).sqrMagnitude;
            if (sqr < nearestSqr)
            {
                nearestSqr = sqr;
                nearest = candidate;
            }
        }

        return nearest;
    }

    private void CreatePrompt()
    {
        _promptCreated = true;
        string text = PromptText;
        if (string.IsNullOrEmpty(text))
        {
            return;
        }

        UI.InteractionPromptView view = UI.InteractionPromptView.Create(transform, text, _interactKey.ToString(), () => PromptAnchor);
        if (view != null)
        {
            _prompt = view.gameObject;
            _prompt.SetActive(false);
        }
    }

    private void Leave()
    {
        HasInteractionFocus = false;
        _player = null;
        s_inRange.Remove(this);
        if (_prompt != null)
        {
            _prompt.SetActive(false);
        }
    }
}
