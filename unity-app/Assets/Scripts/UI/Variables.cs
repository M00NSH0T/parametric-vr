using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using ParametricVR.Core;
using ParametricVR.Parametric;

namespace ParametricVR.Core
{
    [Serializable] public class VariableData { public string name; public double value; public string unit = "mm"; }
    [Serializable] public class BindingData { public string model, parameter, expression; }
}

namespace ParametricVR.UI
{
    /// <summary>
    /// Shared variables (survey D16, Onshape/Fusion user parameters): named values that dimensions
    /// use. Enter "wall = 3" on a dimension to make the variable and link the dimension to it;
    /// "wall*2", "wall+1.5 in" or "width/2" (another dimension of the same part) work in any entry.
    /// A dimension entered as an expression that uses a variable stays linked: changing the variable
    /// (Part → Variables, or "set variable wall to 4") updates every linked dimension at once. A
    /// plain number entered later unlinks that dimension. Saved with the workspace and undoable.
    /// </summary>
    public static class Variables
    {
        static readonly List<VariableData> _list = new List<VariableData>();
        static readonly List<BindingData> _bindings = new List<BindingData>();
        public static IReadOnlyList<VariableData> All => _list;
        public static IReadOnlyList<BindingData> Bindings => _bindings;
        public static readonly HashSet<string> Units = new HashSet<string>{"mm","millimeter","millimeters","millimetre","millimetres","cm","centimeter","centimeters","centimetre","centimetres",
            "m","meter","meters","metre","metres","in","inch","inches","deg","degree","degrees","count"};
        static readonly Regex NamePattern = new Regex(@"^[a-z_][a-z0-9_]*$");
        public static bool IsName(string s) => s != null && NamePattern.IsMatch(s) && !Units.Contains(s);
        public static VariableData Get(string name) => _list.FirstOrDefault(v => v.name == name);
        public static IEnumerable<string> Identifiers(string expression) =>
            Regex.Matches((expression ?? "").ToLowerInvariant(), @"[a-z_][a-z0-9_]*").Cast<Match>().Select(m => m.Value).Where(IsName);
        public static bool Uses(string expression) => Identifiers(expression).Any(id => Get(id) != null);
        public static string Binding(ParametricModel model, string parameter) =>
            model == null ? null : _bindings.FirstOrDefault(b => b.model == model.InstanceId && b.parameter == parameter)?.expression;
        public static int LinkedCount(string name) => _bindings.Count(b => Identifiers(b.expression).Contains(name));

        public static void Bind(ParametricModel model, string parameter, string expression)
        {
            if (model == null) return;
            _bindings.RemoveAll(b => b.model == model.InstanceId && b.parameter == parameter);
            if (!string.IsNullOrEmpty(expression)) _bindings.Add(new BindingData { model = model.InstanceId, parameter = parameter, expression = expression });
        }

        public static string Normalize(string name) => Regex.Replace((name ?? "").Trim().ToLowerInvariant(), @"\s+", "_");

        /// <summary>Make or change a variable and update every dimension linked to it.</summary>
        public static bool Set(string name, double value, string unit, out string message, bool record = true)
        {
            name = Normalize(name);
            if (!IsName(name)) { message = "A variable name starts with a letter and holds only letters, digits and _"; return false; }
            if (!double.IsFinite(value)) { message = "That is not a number"; return false; }
            if (record) WorkspaceHistory.Record();
            var v = Get(name); if (v == null) { v = new VariableData { name = name }; _list.Add(v); }
            v.value = value; v.unit = string.IsNullOrEmpty(unit) ? "mm" : unit;
            int updated = Refresh(name, out string refused);
            message = name + " = " + UnitsUtil.Format(v.value, v.unit) + (updated > 0 ? " · " + updated + " dimension" + (updated == 1 ? "" : "s") + " updated" : "") + (refused != null ? " · " + refused : "");
            AppStatus.Set(message); return true;
        }

        /// <summary>A new variable holding the focused dimension's value, with that dimension linked to it.</summary>
        public static void FromFocused()
        {
            var model = DimensionInput.FocusedModel; var p = model == null ? null : model.Params.Get(DimensionInput.FocusedParameter);
            if (p == null) { AppStatus.Set("Tap a dimension on a part first, then New"); return; }
            int n = 1; while (Get("v" + n) != null) n++;
            string name = "v" + n;
            WorkspaceHistory.Record();
            _list.Add(new VariableData { name = name, value = p.value, unit = p.unit });
            Bind(model, p.name, name);
            AppStatus.Set(name + " = " + UnitsUtil.Format(p.value, p.unit) + " · linked to " + p.label + " · say \"rename variable " + name + " to wall\" to name it");
        }

        /// <summary>Link the focused dimension to a variable (its value follows from now on).</summary>
        public static void LinkFocused(string name)
        {
            var model = DimensionInput.FocusedModel; var p = model == null ? null : model.Params.Get(DimensionInput.FocusedParameter);
            if (p == null) { AppStatus.Set("Tap a dimension on a part first, then tap the variable"); return; }
            if (!DimensionInput.TryApply(model, p.name, name, out string message)) AppStatus.Set(message);
        }

        public static void Step(string name, double delta)
        {
            var v = Get(name); if (v == null) return;
            Set(name, Math.Round(v.value + delta, 9), v.unit, out _);
        }

        public static bool Rename(string from, string to, out string message)
        {
            from = Normalize(from); to = Normalize(to);
            var v = Get(from);
            if (v == null) { message = "No variable called " + from; return false; }
            if (!IsName(to) || Get(to) != null) { message = "Choose an unused name of letters, digits and _"; return false; }
            WorkspaceHistory.Record();
            v.name = to;
            foreach (var b in _bindings) b.expression = Regex.Replace(b.expression, @"\b" + Regex.Escape(from) + @"\b", to, RegexOptions.IgnoreCase);
            message = from + " is now " + to; AppStatus.Set(message); return true;
        }

        public static void Remove(string name)
        {
            WorkspaceHistory.Record();
            _list.RemoveAll(v => v.name == name);
            // Linked dimensions keep their current values and stop following.
            _bindings.RemoveAll(b => Identifiers(b.expression).Contains(name));
            AppStatus.Set("Removed " + name + " · its dimensions keep their values");
        }

        /// <summary>Re-evaluate the dimensions linked to a variable (or to any variable).</summary>
        public static int Refresh(string name, out string refused)
        {
            int count = 0; refused = null;
            var focusModel = DimensionInput.FocusedModel; var focusName = DimensionInput.FocusedParameter;
            var models = UnityEngine.Object.FindObjectsByType<ParametricModel>(UnityEngine.FindObjectsSortMode.None);
            foreach (var b in _bindings.ToArray())
            {
                if (name != null && !Identifiers(b.expression).Contains(name)) continue;
                var model = models.FirstOrDefault(m => m.InstanceId == b.model); if (model == null) continue;
                if (DimensionInput.TryApply(model, b.parameter, b.expression, out string message, false, true)) count++;
                else refused = message;
            }
            if (focusModel != null) DimensionInput.Focus(focusModel, focusName);
            return count;
        }

        public static VariableData[] Capture() => _list.Select(v => new VariableData { name = v.name, value = v.value, unit = v.unit }).ToArray();
        public static BindingData[] CaptureBindings() => _bindings.Select(b => new BindingData { model = b.model, parameter = b.parameter, expression = b.expression }).ToArray();
        public static void Restore(VariableData[] variables, BindingData[] bindings)
        {
            _list.Clear(); if (variables != null) _list.AddRange(variables.Where(v => v != null && IsName(v.name) && double.IsFinite(v.value)));
            _bindings.Clear(); if (bindings != null) _bindings.AddRange(bindings.Where(b => b != null && !string.IsNullOrEmpty(b.expression)));
        }
    }
}
