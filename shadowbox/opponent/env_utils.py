"""Talk to the running Unity game from Python (ML-Agents low-level API).
In Unity: set the agent's Behavior Type to 'Default', then run the Python script, and when it says 'waiting', press PLAY."""
import numpy as np
from mlagents_envs.environment import UnityEnvironment
from mlagents_envs.side_channel.environment_parameters_channel import EnvironmentParametersChannel
from mlagents_envs.side_channel.engine_configuration_channel import EngineConfigurationChannel
from mlagents_envs.base_env import ActionTuple
import onnxruntime as ort

BOT_NAMES = {0: "random", 1: "advance", 2: "retreat", 3: "turtle (held-out)", 4: "flurry (held-out)"}


def connect(time_scale=20.0, env_path=None):
    """Connect to the game.

    env_path (or the SBX_ENV environment variable) points at a standalone build, e.g.
        set SBX_ENV=C:\\...\\shadowbox\\build\\training\\SHADOWBOX_train.exe
    With it set, ML-Agents launches and manages the game itself - no Editor, no Play button,
    runs while the window is unfocused, and is faster. Leave it unset to keep the original
    behaviour of attaching to the Unity Editor when you press PLAY.
    """
    import os
    path = env_path or os.environ.get("SBX_ENV") or None
    params, engine = EnvironmentParametersChannel(), EngineConfigurationChannel()
    if path:
        print("launching standalone env:", path)
        env = UnityEnvironment(file_name=path, side_channels=[params, engine],
                               timeout_wait=180, no_graphics=True)
    else:
        print("waiting: press PLAY in Unity now ...")
        env = UnityEnvironment(file_name=None, side_channels=[params, engine], timeout_wait=180)
    # Send the engine configuration AFTER reset as well as before. Setting it only before the
    # first reset left the env running at 1x real time (measured: exactly 10.0 steps/s, which is
    # the game's own 10 decisions/second), making a 200-round evaluation take over an hour.
    # Re-sending it after reset is what actually takes effect.
    # Pass the FULL engine configuration, the way mlagents-learn does. time_scale alone is not
    # enough: `capture_frame_rate` is what sets Time.captureFramerate, which makes Unity advance a
    # fixed slice of game time per frame and run the loop as fast as it can. With only time_scale
    # set, the env ran at ~1.2x real time (measured) instead of the requested 20-40x.
    cfg = dict(width=84, height=84, quality_level=0, time_scale=time_scale,
               target_frame_rate=-1, capture_frame_rate=60)
    engine.set_configuration_parameters(**cfg)
    env.reset()
    engine.set_configuration_parameters(**cfg)
    return env, params, list(env.behavior_specs.keys())[0]


def play(env, params, name, act_fn, bot, episodes, record=None):
    """Plays `episodes` full rounds against scripted bot number `bot`. act_fn(obs24)->int move.
    record: optional list; every (obs, action) pair is appended. Returns list of (won, health_diff)."""
    params.set_float_parameter("bot_type", float(bot) + 0.5)      # +0.5: floor() in Unity gives `bot`
    results, skip = [], 1                                            # first round after the change still uses the old bot
    while len(results) < episodes:
        ds, ts = env.get_steps(name)
        if len(ts) > 0:
            o = ts.obs[0][0]
            if skip: skip -= 1
            else: results.append((bool(o[0] > o[2]), float(o[0] - o[2])))
        if len(ds) > 0:
            acts = []
            for o in ds.obs[0]:
                a = int(act_fn(o)); acts.append([a])
                if record is not None: record.append((o.copy(), a))
            env.set_actions(name, ActionTuple(discrete=np.array(acts, dtype=np.int32)))
        env.step()
    return results


class MlAgentsOnnx:
    """The ONNX file ML-Agents writes after training (results/<run>/ShadowBoxer.onnx)."""
    def __init__(self, path):
        self.s = ort.InferenceSession(path, providers=["CPUExecutionProvider"])
        print("teacher inputs:", [(i.name, i.shape) for i in self.s.get_inputs()])
        print("teacher outputs:", [o.name for o in self.s.get_outputs()])
        self.out_names = [o.name for o in self.s.get_outputs()]

    # deterministic=True reads the teacher's ARGMAX action instead of a fresh sample.
    # Why it matters for distillation: the sampled output makes the teacher a stochastic policy,
    # so the same observation yields different actions on different visits and a deterministic
    # student can never agree more often than the teacher's modal probability (~17-47% here).
    # Cloning the argmax is a well-defined function the student CAN fit. Evaluation still uses
    # sampling by default, so the teacher is judged as it actually plays.
    deterministic = False

    def __call__(self, obs):
        feed = {}
        for i in self.s.get_inputs():
            if i.name.startswith("obs"): feed[i.name] = np.asarray(obs, dtype=np.float32)[None]
            elif "mask" in i.name: feed[i.name] = np.ones((1, 16), dtype=np.float32)
        out = dict(zip(self.out_names, self.s.run(None, feed)))
        key = "deterministic_discrete_actions" if (self.deterministic and "deterministic_discrete_actions" in out) else "discrete_actions"
        return int(np.asarray(out[key]).reshape(-1)[0])


class LogitsOnnx:
    """My own student MLP: input 'x' (1,24) -> output 'logits' (1,16).

    sample=True draws from softmax(logits) instead of taking the argmax.

    This matters more than it looks. The PPO teacher is a STOCHASTIC policy and its randomness is
    functionally necessary: played deterministically (argmax) the same teacher drops from a 1.00 to
    a 0.00 win rate against the retreating bot, because beating an evasive opponent needs varied
    pressure rather than one repeated best-guess move.

    Training the student with cross-entropy on the teacher's sampled actions is exactly maximum
    likelihood on the teacher's action DISTRIBUTION - so the student already learns the right
    distribution. Taking its argmax at inference throws that away and collapses it to the
    deterministic policy that loses. Sampling preserves it.
    """
    def __init__(self, path, sample=False, temperature=1.0):
        self.s = ort.InferenceSession(path, providers=["CPUExecutionProvider"])
        self.sample, self.temperature = sample, temperature
        self.rng = np.random.default_rng(0)

    def __call__(self, obs):
        logits = self.s.run(None, {"x": np.asarray(obs, dtype=np.float32)[None]})[0].reshape(-1)
        if not self.sample:
            return int(logits.argmax())
        z = logits / max(self.temperature, 1e-6)
        z = z - z.max()
        p = np.exp(z); p /= p.sum()
        return int(self.rng.choice(len(p), p=p))
