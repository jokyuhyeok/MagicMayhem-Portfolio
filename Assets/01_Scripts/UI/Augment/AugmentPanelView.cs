using Cysharp.Threading.Tasks;
using System.Threading;
using UnityEngine;
using UnityEngine.UI;

// 증강 선택 패널(Augments). 카드 3장 등장 → 클릭 → 확인창 → 예면 선택 결과 반환
public class AugmentPanelView : MonoBehaviour
{
    [SerializeField] private AugmentCardView[] _cards;
    [SerializeField] private AugmentConfirmPopup _popup;
    [SerializeField] private GameObject _dim; // 반투명 배경

    [SerializeField] private CanvasGroup _group;
    [SerializeField] private AugmentPanelSkin _skin; // 새 패널 디자인의 남은 새로고침 표시. 비워 두면 건너뜀

    [Header("Reroll Effect")]
    [SerializeField] private AugmentCardView.RerollEffectSettings _rerollEffect = new(); // 등급별 빛 색, 카드 색, 구간별 시간

    [Header("Game Feel")]
    [SerializeField] private Shader _auraShader; // UI/AugmentAura. 카드 뒤 후광과 HUD로 날아가는 빛에 씀
    [SerializeField] private float[] _revealGap = { 0.12f, 0.22f, 0.42f }; // 실버·골드·프리즘 카드가 앞 카드 뒤에 기다리는 시간 (높은 등급일수록 뜸을 들임)
    [SerializeField, Range(0f, 1f)] private float _prismFlash = 0.4f; // 프리즘 카드가 나올 때 화면이 번쩍이는 세기
    [SerializeField] private float _rerollSpinDuration = 0.45f;

    private UniTaskCompletionSource<int> _picked;
    private UniTaskCompletionSource<int> _rerolled;
    private AugmentCardJuice[] _juices;
    private Image _flash;

    private const int MaxRerolls = 2;

    private void Awake()
    {
        _juices = new AugmentCardJuice[_cards.Length];
        for (int i = 0; i < _cards.Length; i++)
        {
            int index = i;
            _cards[i].Clicked += () => _picked?.TrySetResult(index);
            _cards[i].RerollClicked += () => _rerolled?.TrySetResult(index);
            if (!_cards[i].TryGetComponent(out _juices[i])) _juices[i] = _cards[i].gameObject.AddComponent<AugmentCardJuice>();
            _juices[i].Init(_auraShader);
        }
        // 프리팹에서 꺼둔 채로 둠. Awake는 처음 Show(true) 때 불리므로 여기서 숨기면 안 됨
    }

    private void SetCardsLive(int count, bool live)
    {
        for (int i = 0; i < count; i++) _juices[i].SetLive(live);
    }

    // 프리즘 카드가 나올 때 화면 전체가 짧게 하얗게 번쩍임
    private async UniTask FlashAsync(CancellationToken token)
    {
        if (_prismFlash <= 0f) return;
        if (_flash == null)
        {
            var go = new GameObject("PrismFlash", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            var rect = (RectTransform)go.transform;
            rect.SetParent(transform, false);
            rect.anchorMin = new Vector2(-1f, -1f); // 패널보다 넉넉하게 덮음
            rect.anchorMax = new Vector2(2f, 2f);
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            _flash = go.GetComponent<Image>();
            _flash.raycastTarget = false;
        }
        _flash.transform.SetAsLastSibling();
        _flash.gameObject.SetActive(true);
        const float Duration = 0.35f;
        for (float t = 0f; t < Duration; t += Time.unscaledDeltaTime)
        {
            float k = t / Duration;
            _flash.color = new Color(1f, 0.97f, 1f, _prismFlash * (1f - k) * (1f - k));
            await UniTask.Yield(PlayerLoopTiming.Update, token);
        }
        _flash.gameObject.SetActive(false);
    }

    private static int GradeRank(AugmentGrade grade) => grade switch { AugmentGrade.Gold => 1, AugmentGrade.Prism => 2, _ => 0 };

    // 카드를 낮은 등급부터 차례로 뒤집고, 뒤집힐 때마다 등급만큼 튀어 오름. 프리즘은 화면도 번쩍임
    private async UniTask RevealAsync(int count, AugmentOffer[] offers, CancellationToken token)
    {
        int[] order = new int[count];
        for (int i = 0; i < count; i++) order[i] = i;
        System.Array.Sort(order, (a, b) =>
        {
            int byGrade = GradeRank(offers[a].Grade).CompareTo(GradeRank(offers[b].Grade));
            return byGrade != 0 ? byGrade : a.CompareTo(b);
        });

        var opens = new UniTask[count];
        float delay = 0f;
        for (int n = 0; n < count; n++)
        {
            int i = order[n];
            delay += n == 0 ? 0f : _revealGap[GradeRank(offers[i].Grade)];
            opens[n] = OpenOneAsync(i, delay, offers[i].Grade == AugmentGrade.Prism, token);
        }
        await UniTask.WhenAll(opens);
    }

    private async UniTask OpenOneAsync(int i, float delay, bool prism, CancellationToken token)
    {
        await _cards[i].PlayOpenAsync(delay, token);
        if (prism) FlashAsync(token).Forget();
        await _juices[i].PlayRevealPunchAsync(token);
    }

    // 확인창을 처음 켤 때 드는 준비(애니메이터·레이아웃·글자 생성)를 카드가 뒤집히기 전에 미리 끝내 둠.
    // 같은 프레임 안에서 켰다 끄므로 화면에는 보이지 않음. 안 하면 처음 카드를 고를 때 한 번 멈칫함
    private void PrewarmPopup(AugmentOffer[] offers, int count)
    {
        if (_popup == null || _popup.gameObject.activeSelf) return;
        _popup.gameObject.SetActive(true);
        for (int i = 0; i < count; i++) _popup.Bind(offers[i]);
        Canvas.ForceUpdateCanvases();
        _popup.gameObject.SetActive(false);
    }

    private void Show(bool visible)
    {
        gameObject.SetActive(visible);
        if (_dim != null)
        {
            _dim.SetActive(visible);
        }
    }

    private void RefreshRerollButtons(int count, bool[] rerolled, int rerollsLeft, bool hasCandidate)
    {
        for (int i = 0; i < _cards.Length; i++)
        {
            _cards[i].SetRerollInteractable(i < count && !rerolled[i] && rerollsLeft > 0 && hasCandidate);
        }

        if (_skin != null)
        {
            _skin.SetRerollsLeft(rerollsLeft);
        }
    }

    // index번 카드를 다른 증강과 새로 뽑은 등급으로 바꾸고, 등급 색 빛 연출로 공개함
    private async UniTask RerollAsync(int index, AugmentOffer[] offers, AugmentDatabase database, CancellationToken token)
    {
        _group.blocksRaycasts = false; // 연출 중 카드 선택과 중복 리롤을 막음
        offers[index] = database.RollReplacement(offers);

        // 카드가 한 바퀴 도는 동안 빛으로 덮고 내용을 바꿈
        _juices[index].SetLive(false);
        await UniTask.WhenAll(
            _cards[index].PlayRerollAsync(offers[index], _rerollEffect, token),
            _juices[index].PlayRerollSpinAsync(_rerollSpinDuration, token));
        _juices[index].SetLive(true);

        _group.blocksRaycasts = true;
    }

    public async UniTask<AugmentOffer> SelectAsync(AugmentOffer[] offers, AugmentDatabase database, CancellationToken token, System.Func<AugmentOffer, string> save = null)
    {
        if (offers.Length == 0)
        {
            throw new System.ArgumentException("[Augment] 뽑을 증강이 없음", nameof(offers));
        }

        Show(true);
        // 증강이 카드 수보다 적으면 남는 카드는 숨김
        int count = Mathf.Min(offers.Length, _cards.Length);
        for (int i = 0; i < _cards.Length; i++)
        {
            _cards[i].gameObject.SetActive(i < count);
            if (i < count)
            {
                _cards[i].Bind(offers[i], _rerollEffect);
            }
        }

        // 리롤 상태를 지역 변수로 두어 패널을 열 때마다 새로 시작함
        int rerollsLeft = MaxRerolls;
        bool[] rerolled = new bool[count];
        bool hasCandidate = database.CanReroll(count);

        // 낮은 등급부터 차례로 뒤집힘 (높은 등급일수록 뜸을 들이고 세게 등장)
        _group.blocksRaycasts = false; // 등장 연출 중 클릭을 막음
        for (int i = 0; i < count; i++) _juices[i].ResetVisual();
        PrewarmPopup(offers, count);
        await RevealAsync(count, offers, token);
        for (int i = 0; i < count; i++) _cards[i].SetInteractable(true);
        RefreshRerollButtons(count, rerolled, rerollsLeft, hasCandidate);
        SetCardsLive(count, true);
        _group.blocksRaycasts = true; // 연출이 끝난 뒤 입력을 풂

        int index;
        do
        {
            _picked = new UniTaskCompletionSource<int>();
            _rerolled = new UniTaskCompletionSource<int>();

            // 카드 클릭과 리롤 클릭 중 먼저 온 쪽을 처리함
            (int winner, int pickedIndex, int rerollIndex) = await UniTask.WhenAny(_picked.Task, _rerolled.Task).AttachExternalCancellation(token);

            if (winner == 1)
            {
                await RerollAsync(rerollIndex, offers, database, token);
                rerolled[rerollIndex] = true;
                rerollsLeft--;
                RefreshRerollButtons(count, rerolled, rerollsLeft, hasCandidate);
                continue;
            }

            index = pickedIndex;
            _group.blocksRaycasts = false; // 확인창이 떠 있는 동안 카드 클릭 막음
            SetCardsLive(count, false);
            // 고르면 바로 확인창을 띄움. 예전엔 카드 사각형 전체를 빛으로 덮는 연출(0.7초)을 기다려서, 카드 가운데가 하얗게 칠해지고 입력이 멈춘 듯 느껴졌음
            bool ok = await _popup.ConfirmAsync(offers[index], _rerollEffect, token, save);
            _group.blocksRaycasts = true;
            if (ok)
            {
                break;
            }
            SetCardsLive(count, true);
        } while (true);

        // 고른 카드는 크게 빛나며 튀고, 나머지는 떨어지며 사라짐. 빛은 HUD 증강 목록으로 날아감
        _group.blocksRaycasts = false;
        var outro = new UniTask[count];
        for (int i = 0; i < count; i++) outro[i] = i == index ? _juices[i].PlaySelectImpactAsync(token) : _juices[i].PlayDismissAsync(token);
        _juices[index].FlyToHud();
        await UniTask.WhenAll(outro);
        _group.blocksRaycasts = true;

        Show(false);
        return offers[index];
    }
}
