using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Video;

namespace UI
{
    // 일시정지 메뉴의 캐릭터 영상을 이어서 계속 튼다.
    // 영상 중 가장 짧은 것을 기본(Idle)으로 보고, 나머지 영상 사이사이에 끼운다.
    //   예: 영상이 1~5번이고 1번이 가장 짧으면  1 -> 2 -> 1 -> 3 -> 1 -> 4 -> 1 -> 5 -> (처음으로) 1 -> 2 ...
    // 재생과 크로스페이드는 같은 오브젝트의 CharacterProfileVideoView가 한다.
    // 이 오브젝트가 켜질 때(일시정지 메뉴가 열릴 때)마다 처음부터 시작한다.
    public class PauseCharacterVideoPlayer : MonoBehaviour
    {
        [SerializeField] private CharacterProfileVideoView _view;

        [Tooltip("재생할 영상들. 가장 짧은 영상이 기본(Idle)이 되어 나머지 영상 사이사이에 들어간다.")]
        [SerializeField] private VideoClip[] _clips;

        [Tooltip("기본(Idle) 영상 번호(0부터). -1이면 가장 짧은 영상을 자동으로 고른다.")]
        [SerializeField] private int _idleIndex = -1;

        [Tooltip("동작 영상 사이에 Idle을 반복하는 최소 횟수. 0이면 Idle 없이 동작만 이어서 튼다.")]
        [SerializeField, Min(0)] private int _idleRepeatMin = 3;

        [Tooltip("동작 영상 사이에 Idle을 반복하는 최대 횟수.")]
        [SerializeField, Min(0)] private int _idleRepeatMax = 5;

        [Tooltip("각 영상의 처음과 끝을 느리게 흘리는 구간 길이(영상 시간, 초). 0이면 안 늦춘다.")]
        [SerializeField, Min(0f)] private float _edgeSlowSeconds = 1.2f;

        [Tooltip("영상 맨 처음/맨 끝의 재생 속도 배율(0.1~1). 구간 안쪽으로 갈수록 1배속으로 부드럽게 풀린다.")]
        [SerializeField, Range(0.1f, 1f)] private float _edgeSpeed = 0.25f;

        private readonly List<VideoClip> _actions = new List<VideoClip>();
        private VideoClip _idle;
        private int _actionIndex;
        private int _idleLeft;

        private void Awake()
        {
            if (_view == null)
            {
                _view = GetComponent<CharacterProfileVideoView>();
            }
        }

        private void OnEnable()
        {
            BuildOrder();
            _actionIndex = 0;
            _idleLeft = RollIdleRepeat();
            PlayNext();
        }

        // 재생 순서를 만든다: 기본, 영상A, 기본, 영상B ... (기본 영상이 하나뿐이면 그것만 반복)
        // Idle 영상과 동작 영상 목록을 나눈다
        private void BuildOrder()
        {
            _actions.Clear();
            _idle = null;

            if (_clips == null || _clips.Length == 0)
            {
                return;
            }

            int idle = FindIdle();
            if (idle < 0)
            {
                return;
            }

            _idle = _clips[idle];
            for (int i = 0; i < _clips.Length; i++)
            {
                if (i != idle && _clips[i] != null)
                {
                    _actions.Add(_clips[i]);
                }
            }
        }

        private int RollIdleRepeat()
        {
            int min = Mathf.Max(0, _idleRepeatMin);
            int max = Mathf.Max(min, _idleRepeatMax);
            return Random.Range(min, max + 1);
        }

        private int FindIdle()
        {
            if (_idleIndex >= 0 && _idleIndex < _clips.Length && _clips[_idleIndex] != null)
            {
                return _idleIndex;
            }

            int shortest = -1;
            for (int i = 0; i < _clips.Length; i++)
            {
                if (_clips[i] != null && (shortest < 0 || _clips[i].length < _clips[shortest].length))
                {
                    shortest = i;
                }
            }

            return shortest;
        }

        // 한 영상이 끝나기 직전에 CharacterProfileVideoView가 부른다. 다음 영상으로 섞으며 넘어간다
        private void PlayNext()
        {
            if (_view == null || _idle == null)
            {
                return;
            }

            VideoClip clip;
            if (_actions.Count == 0)
            {
                clip = _idle;
            }
            else if (_idleLeft > 0)
            {
                _idleLeft--;
                clip = _idle;
            }
            else
            {
                clip = _actions[_actionIndex % _actions.Count];
                _actionIndex++;
                _idleLeft = RollIdleRepeat();
            }

            _view.PlayOnce(clip, PlayNext, -1f, 0f, 1f, _edgeSlowSeconds, _edgeSpeed);
        }
    }
}
