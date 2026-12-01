using System;
using System.Collections.Generic;
using ElementObstacle;
using UnityEngine;

namespace UI
{
    // 속성 기믹(불 덩굴·전기 셔터 등)에 처음 다가가면 왼쪽 말풍선(TutorialBubbleView)으로 푸는 법을 알려 준다.
    // 게임은 멈추지 않는다. 같은 종류의 기믹은 한 번만 알려 준다 (전기 셔터를 봤으면 전기 차단기·역 문에서는 다시 뜨지 않는다).
    // 기믹 코드는 건드리지 않고, 위치와 충전 완료(IsCharged)만 읽는다. 이미 풀린 기믹에서는 뜨지 않는다.
    public class TutorialGimmickHints : MonoBehaviour
    {
        // 기믹 종류. 같은 종류끼리는 안내를 한 번만 한다.
        public enum GimmickKind
        {
            FireVine,
            Electric,
        }

        [Serializable]
        public class Hint
        {
            public GimmickKind Kind;
            public string Speaker = "부장님";

            [Tooltip("\"대리: \"처럼 이름과 쌍점을 앞에 붙이면 그 줄만 화자가 바뀐다.")]
            [TextArea]
            public string[] Lines;
        }

        [SerializeField] private TutorialBubbleView _bubble;
        [SerializeField] private PartyManager _party;

        [Tooltip("이 거리(m) 안으로 처음 들어오면 안내한다. 높이는 보지 않는다.")]
        [SerializeField, Min(1f)] private float _triggerDistance = 15f;

        [SerializeField]
        private Hint[] _hints =
        {
            new Hint
            {
                Kind = GimmickKind.FireVine,
                Lines = new[] { "저 덩굴은 불로 태워야 길이 열려.", "내 칼로 직접 베야 불이 붙어. C로 나랑 바꿔서 베어 봐!" },
            },
            new Hint
            {
                Kind = GimmickKind.Electric,
                Lines = new[] { "저건 전기로 움직이는 장치야.", "대리, 네 번개 공격으로 충전하면 열려!" },
            },
        };

        private readonly HashSet<GimmickKind> _shown = new HashSet<GimmickKind>();
        private readonly Queue<(Hint hint, ElementChargeSource source)> _queue = new Queue<(Hint, ElementChargeSource)>();
        private ElementChargeSource[] _sources;
        private ElementChargeSource _current;
        private TutorialFlow _flow;
        private float _nextScan;
        private float _nextRefresh;

        private void Awake()
        {
            if (_bubble == null)
            {
                _bubble = FindFirstObjectByType<TutorialBubbleView>(FindObjectsInactive.Include);
            }

            if (_bubble == null)
            {
                _bubble = TutorialBubbleView.CreateRuntime();
            }

            if (_party == null)
            {
                _party = FindFirstObjectByType<PartyManager>();
            }

            _flow = FindFirstObjectByType<TutorialFlow>();
        }

        private void Update()
        {
            // 안내하던 기믹을 다 풀었으면 말풍선을 닫는다
            if (_current != null && _current.IsCharged && _bubble.IsShowing)
            {
                _bubble.Hide();
                _current = null;
            }

            // 말풍선이 비면 기다리던 안내를 띄운다 (덩굴과 셔터처럼 붙어 있는 기믹은 차례로)
            if (!_bubble.IsShowing && _queue.Count > 0)
            {
                (Hint hint, ElementChargeSource source) next = _queue.Dequeue();

                if (next.source == null || !next.source.IsCharged)
                {
                    _bubble.Play(next.hint.Speaker, next.hint.Lines);
                    _current = next.source;
                }
            }

            if (Time.unscaledTime < _nextScan)
            {
                return;
            }

            _nextScan = Time.unscaledTime + 0.25f;
            Scan();
        }

        private void Scan()
        {
            if (_shown.Count >= _hints.Length)
            {
                return;
            }

            // 튜토리얼이 진행 중이면 말풍선은 튜토리얼이 쓴다. 기믹 안내는 튜토리얼이 끝난 뒤에 처음 다가갈 때 띄운다
            if (_flow != null && _flow.IsRunning)
            {
                return;
            }

            IPartyMember member = _party != null ? _party.Current : null;

            if (member == null || member.Transform == null)
            {
                return;
            }

            // 기믹은 웨이브 진행 중에 켜지거나 새로 생길 수 있어 가끔 다시 찾는다
            if (_sources == null || Time.unscaledTime >= _nextRefresh)
            {
                _nextRefresh = Time.unscaledTime + 3f;
                _sources = FindObjectsByType<ElementChargeSource>(FindObjectsSortMode.None);
            }

            Vector3 player = member.Transform.position;
            float limit = _triggerDistance * _triggerDistance;

            foreach (ElementChargeSource source in _sources)
            {
                if (source == null || !source.isActiveAndEnabled || source.IsCharged || !TryGetKind(source, out GimmickKind kind) || _shown.Contains(kind))
                {
                    continue;
                }

                Vector3 delta = source.transform.position - player;
                delta.y = 0f;

                if (delta.sqrMagnitude > limit)
                {
                    continue;
                }

                Hint hint = Array.Find(_hints, h => h != null && h.Kind == kind);

                if (hint == null || hint.Lines == null || hint.Lines.Length == 0)
                {
                    continue;
                }

                _shown.Add(kind);

                if (_bubble.IsShowing)
                {
                    _queue.Enqueue((hint, source));
                }
                else
                {
                    _bubble.Play(hint.Speaker, hint.Lines);
                    _current = source;
                }
            }
        }

        private static bool TryGetKind(ElementChargeSource source, out GimmickKind kind)
        {
            switch (source)
            {
                case FireVineCurtain _:
                    kind = GimmickKind.FireVine;
                    return true;

                case ElectricShopShutter _:
                case ElectricCrossingBarrier _:
                case StationDoor _:
                    kind = GimmickKind.Electric;
                    return true;

                default:
                    kind = default;
                    return false;
            }
        }
    }
}
