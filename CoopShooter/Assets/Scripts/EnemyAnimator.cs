using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

// Speelt de animaties van een vijand-model af: stilstaan, lopen, aanvallen en springen.
// Wordt automatisch toegevoegd door Enemy als er animaties zijn ingesteld.
// De animaties worden overvloeiend gemengd, zodat het er soepel uitziet.
public class EnemyAnimator : MonoBehaviour
{
    private const int Idle = 0, Walk = 1, Attack = 2, Jump = 3;

    private PlayableGraph graph;
    private AnimationMixerPlayable mixer;
    private readonly AnimationClipPlayable[] playables = new AnimationClipPlayable[4];
    private readonly AnimationClip[] clips = new AnimationClip[4];
    private readonly float[] weights = new float[4];

    private float moveAmount;     // 0 = stil, 1 = volle snelheid
    private bool inAir;
    private float attackUntil;
    private float walkSpeed = 1f;

    public void Init(Animator animator, AnimationClip idle, AnimationClip walk, AnimationClip attack, AnimationClip jump, float walkAnimSpeed)
    {
        clips[Idle] = idle;
        clips[Walk] = walk;
        clips[Attack] = attack;
        clips[Jump] = jump;
        walkSpeed = walkAnimSpeed;

        animator.applyRootMotion = false;

        graph = PlayableGraph.Create(name + "_Animaties");
        graph.SetTimeUpdateMode(DirectorUpdateMode.GameTime);

        AnimationPlayableOutput output = AnimationPlayableOutput.Create(graph, "Animatie", animator);
        mixer = AnimationMixerPlayable.Create(graph, 4);
        output.SetSourcePlayable(mixer);

        for (int i = 0; i < 4; i++)
        {
            if (clips[i] == null) continue;
            playables[i] = AnimationClipPlayable.Create(graph, clips[i]);
            graph.Connect(playables[i], 0, mixer, i);
        }

        // Elke vijand begint op een ander moment, zodat ze niet allemaal gelijk lopen
        if (clips[Walk] != null) playables[Walk].SetTime(Random.Range(0f, clips[Walk].length));
        if (clips[Idle] != null) playables[Idle].SetTime(Random.Range(0f, clips[Idle].length));

        graph.Play();
    }

    // Wordt elke frame door Enemy aangeroepen
    public void SetMovement(float amount, bool airborne)
    {
        moveAmount = Mathf.Clamp01(amount);
        inAir = airborne;
    }

    // Aanval-animatie één keer afspelen
    public void TriggerAttack()
    {
        if (clips[Attack] == null) return;
        playables[Attack].SetTime(0f);
        attackUntil = Time.time + Mathf.Min(clips[Attack].length, 1.2f);
    }

    void Update()
    {
        if (!graph.IsValid()) return;

        // Welke animatie moet er nu spelen?
        int target;
        if (Time.time < attackUntil && clips[Attack] != null) target = Attack;
        else if (inAir && clips[Jump] != null) target = Jump;
        else if (moveAmount > 0.1f && clips[Walk] != null) target = Walk;
        else target = clips[Idle] != null ? Idle : Walk;

        // Soepel overvloeien
        float blend = Time.deltaTime * 10f;
        float total = 0f;
        for (int i = 0; i < 4; i++)
        {
            if (clips[i] == null) continue;
            weights[i] = Mathf.MoveTowards(weights[i], i == target ? 1f : 0f, blend);
            total += weights[i];
        }
        for (int i = 0; i < 4; i++)
        {
            if (clips[i] == null) continue;
            mixer.SetInputWeight(i, total > 0f ? weights[i] / total : 0f);
        }

        // Loopanimatie sneller als de vijand sneller gaat
        if (clips[Walk] != null) playables[Walk].SetSpeed(walkSpeed * Mathf.Lerp(0.6f, 1.2f, moveAmount));

        // Herhalende animaties laten doorlopen
        Loop(Idle);
        Loop(Walk);
    }

    void Loop(int i)
    {
        if (clips[i] == null || clips[i].length <= 0f) return;
        double t = playables[i].GetTime();
        if (t > clips[i].length) playables[i].SetTime(t % clips[i].length);
    }

    void OnDestroy()
    {
        if (graph.IsValid()) graph.Destroy();
    }
}
