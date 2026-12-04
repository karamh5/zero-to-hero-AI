using Unity.MLAgents;
using Unity.MLAgents.Actuators;
using Unity.MLAgents.Sensors;
using UnityEngine;

// Put this on Fighter_A (baseline). For self-play also put it on Fighter_B with a different Team Id.
public class ShadowAgent : Agent
{
    public Fighter me;                   // the fighter this agent drives
    public bool randomiseBots = true;    // true: the opponent is a scripted bot picked each round from "bot_type"
    [Range(0f, 1f)] public float botMix = 0f;   // self-play only: chance per round that the opponent is a scripted bot instead
    float[] obs = new float[Fighter.ObsSize];
    float prevMine, prevTheirs;
    // bot_type 0..4 -> controller (3 and 4 are the held-out bots)
    static readonly Controller[] Table = { Controller.BotRandom, Controller.BotAdvance, Controller.BotRetreat, Controller.BotTurtle, Controller.BotFlurry };

    public override void Initialize() { me.controller = Controller.External; }

    // --- self-play round bookkeeping -------------------------------------------------
    // Self-play puts TWO agents on ONE shared Match. The first agent to see IsOver called
    // ResetRound() immediately (EndEpisode -> OnEpisodeBegin runs synchronously), which cleared
    // `over` BEFORE the second agent's OnActionReceived ran. The second agent therefore never
    // saw the round end, never called EndEpisode, and mlagents-learn waited until it threw
    // UnityTimeOutException. These three latches make one round-end visible to BOTH agents in
    // the same frame, let exactly one of them reset, and cache Result before it is zeroed.
    // Single-agent training (stage 1) behaves exactly as before.
    static int overFrame = -1, resetFrame = -1, resultFrame = -1;
    static int cachedResult;

    public override void OnEpisodeBegin()
    {
        if (resetFrame != Time.frameCount) { resetFrame = Time.frameCount; Match.I.ResetRound(); }
        if (randomiseBots)
            SetBot(Mathf.FloorToInt(Academy.Instance.EnvironmentParameters.GetWithDefault("bot_type", 0.5f)));
        else if (botMix > 0f && Random.value < botMix)
            SetBot(Random.Range(0, 3));
        else if (!randomiseBots)
            me.opponent.controller = Controller.External;
        prevMine = me.health; prevTheirs = me.opponent.health;
    }
    void SetBot(int k) { me.opponent.controller = Table[Mathf.Clamp(k, 0, Table.Length - 1)]; }

    public override void CollectObservations(VectorSensor sensor)
    {
        me.Observe(obs);
        sensor.AddObservation(obs);
    }

    public override void OnActionReceived(ActionBuffers actions)
    {
        me.Request((Move)actions.DiscreteActions[0]);
        float dealt = prevTheirs - me.opponent.health, taken = prevMine - me.health;
        AddReward(0.02f * dealt - 0.02f * taken);       // damage dealt minus damage taken

        // ---- REWARD CHANGE 2026-12-02, approved by Karam. See docs/PART5_RESULTS.md section 3. ----
        // The old time cost of -0.0002 made a full 20 s stalemate cost only -0.04, while a single
        // jab is worth +0.08. Stalling was therefore almost free and closing distance was risky, so
        // PPO correctly learned to stand at 2.4 m (outside the 1.45 m reach) spamming LeadHook and
        // never selecting Forward. It beat the bots that walked into range and drew against the
        // rest; self-play collapsed to a zero-variance -0.040 draw every single episode.
        //
        // -0.002 makes a full stalemate cost -0.40 - worse than losing several exchanges - so
        // doing nothing is no longer a safe option.
        AddReward(-0.002f);                             // 10x the old time cost: stalling must hurt

        // Small positive shaping for being inside punching range. The time cost alone says
        // "stop stalling" but gives no gradient saying HOW; this does, without overwhelming the
        // real objective (max +0.20 over a 200-decision round, against +-1 for the outcome).
        // Deliberately one-sided: no penalty for being out of range, so backing off to recover
        // stamina or slip a punch is still allowed.
        if (Vector3.Distance(me.transform.position, me.opponent.transform.position) <= me.analyticReach)
            AddReward(0.001f);
        prevMine = me.health; prevTheirs = me.opponent.health;
        bool roundOver = Match.I.IsOver || overFrame == Time.frameCount;
        if (roundOver)
        {
            overFrame = Time.frameCount;
            // Result is read once per round and cached: the other agent's ResetRound() zeroes it.
            if (resultFrame != Time.frameCount) { resultFrame = Time.frameCount; cachedResult = Match.I.Result; }
            float outcome = (me == Match.I.a ? 1f : -1f) * cachedResult;     // +1 win, -1 loss, 0 draw
            AddReward(outcome);
            EndEpisode();
        }
    }
}
