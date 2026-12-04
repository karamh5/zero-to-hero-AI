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

    public override void OnEpisodeBegin()
    {
        Match.I.ResetRound();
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
        AddReward(-0.0002f);                            // tiny time cost so it does not stall
        prevMine = me.health; prevTheirs = me.opponent.health;
        if (Match.I.IsOver)
        {
            float outcome = (me == Match.I.a ? 1f : -1f) * Match.I.Result;   // +1 win, -1 loss, 0 draw
            AddReward(outcome);
            EndEpisode();
        }
    }
}
