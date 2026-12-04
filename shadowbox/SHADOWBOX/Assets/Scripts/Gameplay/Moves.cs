public enum Move { Idle, Forward, Back, StepLeft, StepRight, Jab, Cross, LeadHook, RearHook, LeadUpper, RearUpper, BodyJab, BodyCross, Block, SlipLeft, SlipRight }

public struct MoveInfo
{
    public float startup, active, recovery, damage, stamina;
    public bool punch, body, rightHand;
    public MoveInfo(float s, float a, float r, float d, float st, bool p = false, bool b = false, bool rh = false)
    { startup = s; active = a; recovery = r; damage = d; stamina = st; punch = p; body = b; rightHand = rh; }
}

public static class Moves
{
    public const int Count = 16;
    public static readonly MoveInfo[] Info =
    {
        new MoveInfo(0,0,0,0,0),                              // Idle
        new MoveInfo(0,0,0,0,0),                              // Forward
        new MoveInfo(0,0,0,0,0),                              // Back
        new MoveInfo(0,0,0,0,0),                              // StepLeft
        new MoveInfo(0,0,0,0,0),                              // StepRight
        new MoveInfo(0.10f,0.10f,0.20f, 4,  6, true,false,false), // Jab
        new MoveInfo(0.18f,0.10f,0.30f, 8, 12, true,false,true),  // Cross
        new MoveInfo(0.22f,0.10f,0.35f,18, 15, true,false,false), // LeadHook
        new MoveInfo(0.25f,0.10f,0.40f,21, 18, true,false,true),  // RearHook
        new MoveInfo(0.25f,0.10f,0.40f,24, 16, true,false,false), // LeadUpper
        new MoveInfo(0.28f,0.10f,0.45f,28, 19, true,false,true),  // RearUpper
        new MoveInfo(0.12f,0.10f,0.25f, 4,  7, true,true,false),  // BodyJab
        new MoveInfo(0.20f,0.10f,0.32f, 9, 13, true,true,true),   // BodyCross
        new MoveInfo(0,0,0,0,0),                              // Block
        new MoveInfo(0.35f,0,0,0,5),                          // SlipLeft
        new MoveInfo(0.35f,0,0,0,5),                          // SlipRight
    };
    public static bool IsCommitted(Move m) { return Info[(int)m].punch || m == Move.SlipLeft || m == Move.SlipRight; }
}
