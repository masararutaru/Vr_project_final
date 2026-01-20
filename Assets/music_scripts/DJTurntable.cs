using UnityEngine;

public class DJController : MonoBehaviour
{
    [Header("音源の設定")]
    public AudioSource bgmSource;   // 音楽
    public AudioSource sfxSource;   // チキチキ用スピーカー
    public AudioClip scratchClip;   // チッという音ネタ

    [Header("チキチキ音の設定")]
    [Range(0f, 1f)]
    public float sfxVolume = 0.3f;

    [Tooltip("一度鳴ったら最低何秒あけるか（保険）")]
    public float minTimeBetweenHits = 0.12f;

    [Header("前後ろ検出（弱めでOK）")]
    [Tooltip("回転軸（ローカル）。通常は盤の回転軸=Y（0,1,0）")]
    public Vector3 rotationAxisLocal = new Vector3(0f, 1f, 0f);

    [Tooltip("これ未満の回転は無視（手ブレ・微振動対策）")]
    public float deadzoneDegrees = 2.0f;

    [Tooltip("止まってた判定：この秒数以上 有意な回転が無ければ“停止中”扱い")]
    public float idleResetTime = 0.15f;

    [Tooltip("動かし始め判定：この角度以上の“前”or“後ろ”回転が入った瞬間に鳴らす")]
    public float startTriggerDegrees = 6.0f;

    [Header("BGM（任意：動かし始めに少しだけ出すなら）")]
    public bool enableBgm = true;
    public float bgmTargetVolume = 1.0f;
    public float bgmFadeTime = 0.2f;

    // 内部
    private Quaternion lastRotation;
    private float lastScratchTime = -999f;

    private float lastSignificantMoveTime = -999f;
    private bool isIdle = true;

    private float moveAccum = 0f;          // “前後ろ軸”成分だけの累積
    private int lastDirection = 0;         // -1 / 0 / +1
    private float bgmVel = 0f;

    void Start()
    {
        lastRotation = transform.rotation;

        // AudioSourceの自動取得
        if (bgmSource == null || sfxSource == null)
        {
            AudioSource[] sources = GetComponents<AudioSource>();
            if (sources.Length >= 2)
            {
                if (bgmSource == null) bgmSource = sources[0];
                if (sfxSource == null) sfxSource = sources[1];
            }
        }

        // BGM初期化
        if (bgmSource != null)
        {
            bgmSource.loop = true;
            bgmSource.pitch = 1.0f;
            bgmSource.volume = 0f;
            if (!bgmSource.isPlaying) bgmSource.Play();
        }

        // SFX初期化
        if (sfxSource != null && scratchClip != null)
            sfxSource.clip = scratchClip;

        lastSignificantMoveTime = Time.time;
    }

    void Update()
    {
        // 前フレーム→今フレームの回転差分を取得
        Quaternion delta = transform.rotation * Quaternion.Inverse(lastRotation);

        // delta を angle-axis にして、どの軸回転かを見る
        delta.ToAngleAxis(out float deltaAngle, out Vector3 deltaAxisWorld);
        if (deltaAngle > 180f) deltaAngle -= 360f;

        // 盤の“前後ろ”判定に使う軸（ワールド）
        Vector3 axisWorld = transform.TransformDirection(rotationAxisLocal.normalized);

        // delta の回転軸が、盤の軸と同方向か逆方向か（符号）を見る
        float axisDot = Vector3.Dot(deltaAxisWorld.normalized, axisWorld.normalized);
        float signedDelta = Mathf.Sign(axisDot) * Mathf.Abs(deltaAngle);

        // “前後ろ軸以外”の回転が混ざると axisDot が小さくなるので、弱めにフィルタ
        // ※ ここが「前後ろだけ検出」の肝。0.5くらいでゆるく、0.8で厳しく。
        const float axisMatchThreshold = 0.55f;
        bool isMostlyForwardBackward = Mathf.Abs(axisDot) >= axisMatchThreshold;

        // 微小回転・軸違いは無視（ワンワン対策）
        bool isSignificant = isMostlyForwardBackward && Mathf.Abs(signedDelta) >= deadzoneDegrees;

        // 停止/稼働の判定
        if (isSignificant)
        {
            lastSignificantMoveTime = Time.time;

            // 方向（前=+1 / 後=-1）
            int dir = signedDelta > 0 ? +1 : -1;

            // Idle→動き始め になった瞬間だけ、累積を開始
            if (isIdle)
            {
                isIdle = false;
                moveAccum = 0f;
                lastDirection = dir;
            }

            // 方向が変わったら、検出を弱めにしたいなら累積をリセット（誤爆防止）
            if (dir != lastDirection)
            {
                moveAccum = 0f;
                lastDirection = dir;
            }

            // “前後ろ軸”成分だけを累積
            moveAccum += Mathf.Abs(signedDelta);

            // --- 動かし始めだけ鳴らす ---
            // 「止まってた→動いた」状態で、一定角度以上動いたら1回だけ鳴らす
            bool coolDownOver = (Time.time - lastScratchTime) >= minTimeBetweenHits;

            if (coolDownOver && moveAccum >= startTriggerDegrees)
            {
                PlayScratchSE();
                lastScratchTime = Time.time;

                // この“動作中”はもう鳴らさないため、十分大きい値を入れてロック
                //（止まって idle になったら解除される）
                moveAccum = -999f;
            }
        }
        else
        {
            // 有意な回転がない時間が続いたら idle 扱いに戻す（次の動かし始めを検出できる）
            if (!isIdle && (Time.time - lastSignificantMoveTime) >= idleResetTime)
            {
                isIdle = true;
                moveAccum = 0f;
                lastDirection = 0;
            }
        }

        // --- BGM（任意） ---
        if (enableBgm && bgmSource != null)
        {
            float target = 0f;

            // 「動かしている最中」だけBGMを出す（動かし始めのSEとは干渉しにくい）
            if (!isIdle) target = bgmTargetVolume;

            bgmSource.volume = Mathf.SmoothDamp(bgmSource.volume, target, ref bgmVel, bgmFadeTime);
        }
        else if (bgmSource != null)
        {
            bgmSource.volume = 0f;
        }

        lastRotation = transform.rotation;
    }

    void PlayScratchSE()
    {
        if (sfxSource == null || sfxSource.clip == null) return;

        // ピッチをランダムにして自然にする
        sfxSource.pitch = Random.Range(0.9f, 1.1f);

        // 指定音量で鳴らす
        sfxSource.PlayOneShot(sfxSource.clip, sfxVolume);

        // BGMを瞬時にカット（欲しければ）
        if (bgmSource != null) bgmSource.volume = 0f;
    }
}
