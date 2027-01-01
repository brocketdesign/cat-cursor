// "Hide while typing": keyboard input makes the cat run off to a random side and fade out;
// it stays gone while the keys keep coming, and comes back once typing stops (or the pointer moves).
sealed class TypingFlee
{
    public const double Quiet = 1.6;          // seconds without a key before the cat comes back
    public bool typing, fleeing, fled;
    public int dir = 1;
    public double fleeT, sinceTyped = 999;

    public void Step(double dt, bool typed, bool pointerMoved, bool deaf, bool hideTyping, double realIdle)
    {
        if (typed) sinceTyped = 0; else sinceTyped += dt;
        if (typed && !deaf && hideTyping && realIdle > 0.3) typing = true;
        if (typing && !fleeing && !fled) { fleeing = true; dir = M.random(0, 1) < 0.5 ? -1 : 1; fleeT = 0; }
        if (fleeing) fleeT += dt;
        if (!hideTyping || pointerMoved || deaf || sinceTyped > Quiet) typing = false;     // pointer moved, or the typing stopped
        if (!typing) { fleeing = false; fled = false; }
    }

    // Called with the canvas opacity each frame: once it has faded out, stay gone (no second flee).
    public void FadeDone(double fade)
    {
        if (fleeing && fade < 0.02) { fleeing = false; fled = true; }
    }
}
