using System;
using TMPro;
using UnityEngine;

namespace Mycelium
{
    // The typed value next to a slider. Click it, type any number, Enter applies, Esc cancels.
    internal sealed class NumberBox : MonoBehaviour
    {
        // The last text we put in the box. If it is still the same, nothing was typed.
        private string given;
        private TMP_InputField field;
        private Frame line;

        // shown is the normal text, like "x1.5", and plain is what you edit, like "1.5".
        // apply gets what was typed and says whether it could be used.
        public static TMP_InputField Add(Transform parent, Func<string> shown, Func<string> plain, Func<string, bool> apply)
        {
            TMP_InputField f = Ui.Input(parent, 20, Theme.Pink);
            f.textComponent.characterSpacing = 6f;
            var box = f.gameObject.AddComponent<NumberBox>();
            box.field = f;
            var bg = f.targetGraphic;
            box.line = Ui.Frame(f.transform, Theme.LineDim);
            box.line.Shown = false;
            var p = Ui.On(f);
            p.Enter = () => box.line.Shown = true;
            p.Exit = () => box.line.Shown = f.isFocused;
            box.Put(shown());
            f.onSelect.AddListener(_ =>
            {
                box.Put(plain());
                box.line.Shown = true;
                box.line.Color = Theme.Pink;
                bg.color = Theme.Field;
                f.textComponent.color = Theme.Text;
                MenuPanel.TypingStarted();
            });
            f.onEndEdit.AddListener(text =>
            {
                string typed = (text ?? "").Trim();
                bool used = false;
                if (!f.wasCanceled && typed != box.given)
                {
                    try { used = apply(typed); }
                    catch (Exception ex) { Log.Error("UI", "Using the number '" + typed + "' failed: " + ex); }
                    if (!used) MenuPanel.Status(string.Format(L.T("ui.notNumber"), typed));
                }
                box.line.Shown = false;
                box.line.Color = Theme.LineDim;
                bg.color = new Color(0, 0, 0, 0);
                f.textComponent.color = Theme.Pink;
                box.Put(shown());
                MenuPanel.TypingEnded();
            });
            return f;
        }

        private void Put(string text)
        {
            given = (text ?? "").Trim();
            field.SetTextWithoutNotify(given);
        }

        // For live values. Nothing changes while it is being typed over.
        public static void Show(TMP_InputField f, string text)
        {
            if (f == null || f.isFocused) return;
            var box = f.GetComponent<NumberBox>();
            if (box.given != text) box.Put(text);
        }
    }
}
