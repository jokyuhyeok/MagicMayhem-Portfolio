using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Enemy
{
    // 적 테스트 씬에서 플레이어가 죽지 않게 지금 조작 중인 파티 멤버를 계속 무적으로 둔다. 테스트 씬에서만 쓴다.
    // 무적은 피격 후 무적과 같은 단계에서 피해를 막으므로, 패링과 대시 회피 판정은 그대로 동작하고 피격 반응만 나오지 않는다.
    // 교체가 끝나면 매니저가 빠진 캐릭터의 무적을 풀기 때문에, 매 프레임 새로 조작 중인 멤버에게 다시 건다
    // 토글 키로 무적을 켜고 끄며, 상태와 키 가이드를 화면 텍스트에 표시한다
    public class EnemyTestPlayerInvincible : MonoBehaviour
    {
        [SerializeField] private bool _startEnabled;
        [SerializeField] private Key _toggleKey = Key.I;

        [Tooltip("무적 상태와 키 가이드를 표시할 텍스트. 비워 두면 표시하지 않는다.")]
        [SerializeField] private TMP_Text _statusText;

        private PartyManager _party;
        private IPartyMember _applied;
        private bool _enabled;

        private void Start()
        {
            _party = FindAnyObjectByType<PartyManager>();
            _enabled = _startEnabled;
            RefreshStatus();
        }

        private void Update()
        {
            if (!GamePause.IsPaused && Keyboard.current != null && Keyboard.current[_toggleKey].wasPressedThisFrame)
            {
                _enabled = !_enabled;

                if (!_enabled)
                    Release();

                RefreshStatus();
            }

            if (!_enabled || _party == null)
                return;

            _applied = _party.Current;
            _applied?.SetInvincible(true);
        }

        private void OnDisable()
        {
            Release();
        }

        private void Release()
        {
            _applied?.SetInvincible(false);
            _applied = null;
        }

        private void RefreshStatus()
        {
            if (_statusText == null)
                return;

            string state = _enabled ? "<color=#5CFF7A>ON</color>" : "<color=#FF6B6B>OFF</color>";
            _statusText.text = $"플레이어 무적: {state}\n[{_toggleKey}] 무적 켜기/끄기";
        }
    }
}
