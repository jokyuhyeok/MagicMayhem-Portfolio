using UnityEngine;

// 시연 영상 녹화용 (테스트 씬에만 둔다): 화면에 보이는 UI를 모두 숨기고, 맞아도 죽지 않는 적을 만든다
//   UI: 모든 Canvas(HUD, 적 체력바, 락온 표식 등)와 데미지 숫자를 끈다. 플레이 중에 새로 생기는 것도 주기적으로 찾아 끈다
//   불사 적: ImmortalEnemies에 넣은 적은 맞을 때마다 체력을 다시 채운다 (한 방에 죽지 않게 씬에서 최대 체력도 크게 둔다) (맞는 반응은 그대로)
public class PlayerBDemoRecordingView : MonoBehaviour
{
    [Tooltip("켜면 화면의 모든 UI를 숨긴다")]
    [SerializeField] private bool _hideUi = true;

    [Tooltip("새로 생긴 UI를 찾는 주기(초)")]
    [SerializeField, Min(0.1f)] private float _scanInterval = 0.25f;

    [Tooltip("죽지 않게 할 적 (체력이 닳아도 바로 다시 채운다)")]
    [SerializeField] private Enemy.EnemyHealth[] _immortalEnemies;

    private float _nextScan;

    private void LateUpdate()
    {
        RefillEnemies();

        if (!_hideUi || Time.unscaledTime < _nextScan) return;

        _nextScan = Time.unscaledTime + _scanInterval;
        HideUi();
    }

    private void RefillEnemies()
    {
        if (_immortalEnemies == null) return;

        for (int i = 0; i < _immortalEnemies.Length; i++)
        {
            Enemy.EnemyHealth health = _immortalEnemies[i];

            if (health != null && health.CurrentHealth < health.MaxHealth) health.Restore(health.MaxHealth);
        }
    }

    private static void HideUi()
    {
        foreach (Canvas canvas in FindObjectsByType<Canvas>(FindObjectsSortMode.None))
        {
            if (canvas.enabled) canvas.enabled = false;
        }

        GameObject floating = GameObject.Find("FloatingDamageManager");
        if (floating != null && floating.activeSelf) floating.SetActive(false);
    }
}
