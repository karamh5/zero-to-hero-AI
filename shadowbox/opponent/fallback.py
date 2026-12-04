"""Scripted guard policy: block when threatened, step back when too close, jab only when adjacent.
Works on the 24-number state vector (same order as Fighter.Observe). Shared by laptop tests and the Pi."""
R_DIAG = 5.6 * 1.414


def fallback_action(s):
    dist = float(s[6]) * R_DIAG
    threat = s[19] > 0.5 and s[14] < 0.5            # opponent is winding up or hitting
    if threat and dist < 1.9: return 13            # Block
    if dist < 0.9: return 2                        # Back
    if dist <= 1.45 and s[1] > 0.3: return 5       # Jab
    return 13 if dist < 2.2 else 0                 # Block if nearby, otherwise Idle
