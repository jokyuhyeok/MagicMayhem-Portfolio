using UnityEngine;
using UnityEngine.Video;

namespace UI
{
    public sealed class TitleCharacterVideo : MonoBehaviour
    {
        [SerializeField] private CharacterProfileVideoView _view;
        [SerializeField] private VideoClip _idleClip;

        private void Start()
        {
            if (_view != null)
            {
                _view.PlayLoop(_idleClip);
            }
        }
    }
}
