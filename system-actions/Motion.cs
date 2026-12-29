using System;

namespace Amadeus.Actions
{
    // Only fixed enum-like strings reach the page. No caption, label, identifier,
    // screen position or user-controlled text is part of a motion.
    public sealed class Motion
    {
        public string expression { get; private set; }
        public string[] gestures { get; private set; }
        public object state { get; private set; }
        public object pickup { get; private set; }
        readonly string legacyState, legacyGesture, legacyHand;

        Motion(string face, string actions, string phase = "idle", string fallback = "none", string hand = null)
        {
            expression = face;
            legacyState = phase;
            legacyGesture = fallback;
            legacyHand = hand;
            gestures = actions.Split(' ');
            state = new { type = "state", detail = new { state = phase, action = fallback, text = "" } };
            if (hand != null) pickup = new { type = "pickup", phase = hand, shortcut = false };
        }
        // Native host adapter. Use Stage.Update(new State(...)) and Stage.Pickup.
        public void Emit(Action<string, string> setState, Action<string, bool> setPickup)
        {
            if (setState != null) setState(legacyState, legacyGesture);
            if (legacyHand != null && setPickup != null) setPickup(legacyHand, false);
        }
        internal static Motion Map(string name, string status)
        {
            bool transfer = name == "file.copy" || name == "file.move" || name == "file.classify" || name == "file.rename";
            bool restore = name == "file.restore";
            switch (status)
            {
                case "refused": return new Motion("firm", "refuse", "idle", "raise_hand",
                    transfer ? "return" : restore ? "clear" : null);
                case "failed": case "cancelled":
                    return new Motion(status == "failed" ? "concerned" : "neutral", transfer ? "put_back" : "settle",
                        "idle", "none", transfer ? "return" : restore ? "clear" : null);
                case "clarify": return new Motion("curious", "think ask", "thinking");
                case "pending": return new Motion("attentive", "wait", "thinking");
                case "noop": return new Motion("neutral", "settle");
                case "read":
                    return new Motion("attentive", name == "icon.find" ? "look point" : "turn_page");
                case "preview": case "confirm":
                    if (name == "mode.focus") return new Motion("focused", "focus_timer");
                    if (name == "mode.rest") return new Motion("relaxed", "stretch");
                    if (name == "system.shutdown" || name == "system.restart" || name == "window.close" ||
                        name == "app.uninstall") return new Motion("firm", "warn", "idle", "raise_hand");
                    return new Motion("curious", "point", "thinking", "none", transfer ? "preview" : restore ? "stored" : null);
                case "working":
                    return new Motion("focused", transfer ? "pick_up carry" : restore ? "reach" : "press_button",
                        "thinking", "none", transfer ? "reach" : null);
                case "undone": return new Motion("relieved", "put_back nod", "idle", "nod", restore ? "restore" : null);
                case "done":
                    string move = transfer ? "place celebrate" : name == "note.remove" ? "wipe nod" :
                        name == "timer.start" ? "nod focus_timer" : "nod";
                    return new Motion("pleased", move, "idle", "nod", transfer ? "store" : null);
                case "due": return new Motion("alert", "raise_hand", "idle", "raise_hand");
                default: return new Motion("neutral", "settle");
            }
        }
    }
}
