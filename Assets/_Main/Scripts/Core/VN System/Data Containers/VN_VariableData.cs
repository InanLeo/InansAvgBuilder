using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace VISUALNOVEL
{

    [System.Serializable]
    public class VN_VariableData
    {
        public string name;
        public string value;
        public string type;

        internal void Write(object scalar)
        {
            type = scalar == null ? "String" : scalar.GetType().Name;
            value = System.Convert.ToString(scalar, System.Globalization.CultureInfo.InvariantCulture);
            if (scalar is float f) value = f.ToString("R", System.Globalization.CultureInfo.InvariantCulture);
            if (scalar is double d) value = d.ToString("R", System.Globalization.CultureInfo.InvariantCulture);
        }

        internal bool TryRead(out object scalar)
        {
            scalar = value;
            var invariant = System.Globalization.CultureInfo.InvariantCulture;
            const System.Globalization.NumberStyles number = System.Globalization.NumberStyles.Float;
            switch (type)
            {
                case null:
                case "":
                    // Preserve inference only for untyped legacy records.
                    if (bool.TryParse(value, out bool flag)) scalar = flag;
                    else if (int.TryParse(value, out int integer)) scalar = integer;
                    else if (float.TryParse(value, out float amount)) scalar = amount;
                    return true;
                case "String": return value != null;
                case "Boolean" when bool.TryParse(value, out var b): scalar = b; return true;
                case "Int32" when int.TryParse(value, System.Globalization.NumberStyles.Integer, invariant, out var i):
                    scalar = i; return true;
                case "Single" when float.TryParse(value, number, invariant, out var f) && !float.IsNaN(f) && !float.IsInfinity(f):
                    scalar = f; return true;
                case "Double" when double.TryParse(value, number, invariant, out var d) && !double.IsNaN(d) && !double.IsInfinity(d):
                    scalar = d; return true;
                default: return false;
            }
        }
    }
}
