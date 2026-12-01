using UnityEngine;

namespace UI
{
    // 미리 구워 둔 미니맵 이미지와, 그 이미지가 덮는 월드 범위(XZ)를 담는다.
    // Tools > Minimap > Bake Current Scene 메뉴가 만들고 갱신한다.
    public class MinimapData : ScriptableObject
    {
        [SerializeField] private Texture2D _texture;

        [Tooltip("이미지 왼쪽 아래 모서리의 월드 좌표 (X, Z).")]
        [SerializeField] private Vector2 _worldMin;

        [Tooltip("이미지가 덮는 월드 크기 (X, Z).")]
        [SerializeField] private Vector2 _worldSize;

        public Texture2D Texture => _texture;

        public Vector2 WorldMin => _worldMin;

        public Vector2 WorldSize => _worldSize;
    }
}
