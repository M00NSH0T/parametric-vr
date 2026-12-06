using System;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using ParametricVR.Core;
using ParametricVR.Interaction;
using ParametricVR.Parametric;

namespace ParametricVR.UI
{
    public static class DimensionInput
    {
        public static ParametricModel FocusedModel {get;private set;}
        public static string FocusedParameter {get;private set;}
        public static void Focus(ParametricModel model,string name)
        {if(FocusedModel==model&&FocusedParameter==name)return;FocusedModel=model;FocusedParameter=name;var p=model==null?null:model.Params.Get(name);if(p!=null)AppStatus.Set(p.label+" · grab a grip with grip to resize · right stick up/down fine-tunes · click the value to type it");}
        public static void Open(ParametricModel model,string name){Focus(model,name);DimensionNumpad.Open(model,name);}
        public static bool TryApply(ParametricModel model,string name,string input,out string message,bool recordHistory=true,bool keepBinding=false)
        {
            var parameter=model==null?null:model.Params.Get(name);
            if(parameter==null){message="Select an editable dimension first";return false;}
            string raw=(input??"").Trim();
            // "wall = 3": make (or change) a variable and link this dimension to it.
            var define=Regex.Match(raw.ToLowerInvariant(),@"^([a-z_][a-z0-9_]*)\s*=\s*(.+)$");
            if(define.Success&&Variables.IsName(define.Groups[1].Value))
            {
                string variable=define.Groups[1].Value;
                if(!TryApply(model,name,define.Groups[2].Value,out message,recordHistory,true))return false;
                Variables.Set(variable,parameter.value,parameter.unit,out _,false);Variables.Bind(model,name,variable);
                message=variable+" = "+UnitsUtil.Format(parameter.value,parameter.unit)+" · "+parameter.label+" follows it";AppStatus.Set(message);return true;
            }
            if(!Arithmetic(input,parameter,out input,out string arithmeticError,model)){message=arithmeticError;return false;}
            if(model.IsLocked||AssemblySystem.IsSimulating){message="Pause physics and unlock the part before editing";return false;}
            var match=Regex.Match(input.Trim().ToLowerInvariant(),@"^(-?(?:\d+(?:\.\d*)?|\.\d+)(?:e[+-]?\d+)?)(?:\s+(\d+)\s*/\s*(\d+)|\s*/\s*(\d+))?\s*(mm|millimeters?|millimetres?|cm|centimeters?|centimetres?|m|meters?|metres?|in|inch|inches|""|deg|degrees?|count)?$");
            if(!match.Success||!double.TryParse(match.Groups[1].Value,NumberStyles.Float,CultureInfo.InvariantCulture,out double value))
            {message="Enter a number, optionally with mm, cm, m or in";return false;}
            if(match.Groups[2].Success)
            {double numerator=double.Parse(match.Groups[2].Value,CultureInfo.InvariantCulture),denominator=double.Parse(match.Groups[3].Value,CultureInfo.InvariantCulture);if(denominator==0){message="Fraction denominator must be positive";return false;}value+=Math.Sign(value==0?1:value)*numerator/denominator;}
            if(match.Groups[4].Success){double denominator=double.Parse(match.Groups[4].Value,CultureInfo.InvariantCulture);if(denominator==0){message="Fraction denominator must be positive";return false;}value/=denominator;}
            string unit=match.Groups[5].Value;
            if(unit=="")unit=DisplayUnits.For(parameter.unit);
            else if(unit.StartsWith("mm")||unit.StartsWith("milli"))unit="mm";
            else if(unit.StartsWith("cm")||unit.StartsWith("centi"))unit="cm";
            else if(unit=="m"||unit.StartsWith("meter")||unit.StartsWith("metre"))unit="m";
            else if(unit=="\""||unit.StartsWith("in"))unit="in";
            else if(unit.StartsWith("deg"))unit="deg";
            bool length=parameter.unit=="mm"||parameter.unit=="cm"||parameter.unit=="m"||parameter.unit=="in";
            bool enteredLength=unit=="mm"||unit=="cm"||unit=="m"||unit=="in";
            if(length!=enteredLength||!length&&unit!=parameter.unit){message="Use "+parameter.unit+" for this dimension";return false;}
            // Round off conversion noise (1.5 in arrived as 38.099999999999994 mm);
            // nine decimals keep sub-micrometre precision in any length unit.
            if(length)value=Math.Round(value*MetersPerUnit(unit)/MetersPerUnit(parameter.unit),9);
            if(!double.IsFinite(value)||value<parameter.min-1e-8||value>parameter.max+1e-8||parameter.unit=="count"&&parameter.name!="turns"&&Math.Abs(value-Math.Round(value))>1e-8)
            {message="Allowed: "+UnitsUtil.Format(parameter.min,parameter.unit)+"–"+UnitsUtil.Format(parameter.max,parameter.unit);return false;}
            Focus(model,name);if(recordHistory)WorkspaceHistory.Record();model.SetParameter(name,value);
            string unlinked=null;
            if(!keepBinding)
            {
                // An expression that uses a variable keeps the dimension linked; a number or a relative step unlinks it.
                string previous=Variables.Binding(model,name);bool relative=raw.Length>0&&(raw[0]=='+'||raw[0]=='*'||raw[0]=='/');
                string link=!relative&&Variables.Uses(raw)?raw.ToLowerInvariant():null;
                Variables.Bind(model,name,link);if(previous!=null&&link==null)unlinked=previous;
            }
            string linked=Variables.Binding(model,name);
            message=parameter.label+" · "+UnitsUtil.Format(parameter.value,parameter.unit)+(linked!=null?" = "+linked:"")+(unlinked!=null?" · no longer follows "+unlinked:"")+(model.IsCurrent?"":" · rebuilding");AppStatus.Set(message);return true;
        }
        static double MetersPerUnit(string unit)=>unit=="mm"?.001:unit=="cm"?.01:unit=="in"?.0254:1;
        /// <summary>Arithmetic and relative entry (survey: MoI expressions, Blender advanced input):
        /// "+5" adds to the current value, "*2" and "/2" scale it, "(20+5)*2 in" and "40-3.5" are
        /// worked out. Plain numbers and fractions such as "3 1/2 in" pass through unchanged.</summary>
        public static bool Arithmetic(string input,ParameterDef parameter,out string result,out string error,ParametricModel model=null)
        {
            result=input;error=null;var text=(input??"").Trim();
            // A trailing word is a unit only if it is one; otherwise it names a variable or dimension ("wall*2").
            var unitMatch=Regex.Match(text,@"(?<![A-Za-z0-9_])[a-zA-Z""]+\s*$");
            if(unitMatch.Success&&unitMatch.Value.Trim()!="\""&&!Variables.Units.Contains(unitMatch.Value.Trim().ToLowerInvariant()))unitMatch=Match.Empty;
            string unit=unitMatch.Success?unitMatch.Value.Trim():"";
            string expression=(unitMatch.Success?text.Substring(0,unitMatch.Index):text).Trim();
            if(expression.Length==0)return true;
            bool relative=expression[0]=='+'||expression[0]=='*'||expression[0]=='/';
            bool named=Regex.IsMatch(expression,@"[A-Za-z_]");
            bool worked=named||expression.IndexOfAny(new[]{'+','*','(',')'},1)>=0||Regex.IsMatch(expression,@"[\d.)]\s*-\s*[\d.(]");
            if(!relative&&!worked)return true;
            string lower=unit.ToLowerInvariant();
            string shown=unit==""?DisplayUnits.For(parameter.unit):lower.StartsWith("mm")||lower.StartsWith("milli")?"mm":lower.StartsWith("cm")||lower.StartsWith("centi")?"cm":lower=="m"||lower.StartsWith("met")?"m":lower.StartsWith("in")||unit=="\""?"in":lower.StartsWith("deg")?"deg":parameter.unit;
            if(relative)
            {
                double current=DisplayUnits.IsLength(parameter.unit)&&DisplayUnits.IsLength(shown)?DisplayUnits.Convert(parameter.value,parameter.unit,shown):parameter.value;
                expression=current.ToString("R",CultureInfo.InvariantCulture)+expression;
            }
            int at=0;double value;
            _resolve=id=>Resolve(id,shown,model);
            try{value=Sum(expression,ref at);Skip(expression,ref at);if(at!=expression.Length)throw new FormatException("unexpected '"+expression[at]+"'");}
            catch(Exception e){error="Could not work out "+text+" ("+e.Message+")";return false;}
            finally{_resolve=null;}
            if(!double.IsFinite(value)){error="That works out to no number";return false;}
            result=value.ToString("0.#########",CultureInfo.InvariantCulture)+(unit==""?"":" "+unit);return true;
        }
        [ThreadStatic] static Func<string,double> _resolve;
        /// <summary>A variable, or another dimension of the same part, in the unit the entry is worked in.</summary>
        static double Resolve(string id,string unit,ParametricModel model)
        {
            var variable=Variables.Get(id);double value;string from;
            if(variable!=null){value=variable.value;from=variable.unit;}
            else
            {
                var p=model==null?null:model.Params.Get(id)??model.Params.parameters.FirstOrDefault(q=>q.label!=null&&Variables.Normalize(q.label)==id);
                if(p==null)throw new FormatException("no variable or dimension called "+id);
                value=p.value;from=p.unit;
            }
            if(from==unit)return value;
            if(DisplayUnits.IsLength(from)&&DisplayUnits.IsLength(unit))return DisplayUnits.Convert(value,from,unit);
            throw new FormatException(id+" is in "+from);
        }
        static void Skip(string s,ref int i){while(i<s.Length&&char.IsWhiteSpace(s[i]))i++;}
        static double Sum(string s,ref int i)
        {
            double v=Product(s,ref i);
            while(true){Skip(s,ref i);if(i<s.Length&&(s[i]=='+'||s[i]=='-')){char op=s[i++];double r=Product(s,ref i);v=op=='+'?v+r:v-r;}else return v;}
        }
        static double Product(string s,ref int i)
        {
            double v=Unary(s,ref i);
            while(true){Skip(s,ref i);if(i<s.Length&&(s[i]=='*'||s[i]=='/')){char op=s[i++];double r=Unary(s,ref i);if(op=='/'&&r==0)throw new DivideByZeroException("divide by zero");v=op=='*'?v*r:v/r;}else return v;}
        }
        static double Unary(string s,ref int i)
        {
            Skip(s,ref i);if(i>=s.Length)throw new FormatException("missing number");
            if(s[i]=='-'){i++;return -Unary(s,ref i);}if(s[i]=='+'){i++;return Unary(s,ref i);}
            if(s[i]=='('){i++;double v=Sum(s,ref i);Skip(s,ref i);if(i>=s.Length||s[i]!=')')throw new FormatException("missing )");i++;return v;}
            if(char.IsLetter(s[i])||s[i]=='_')
            {
                int first=i;while(i<s.Length&&(char.IsLetterOrDigit(s[i])||s[i]=='_'))i++;
                if(_resolve==null)throw new FormatException("names need a part");
                return _resolve(s.Substring(first,i-first).ToLowerInvariant());
            }
            int start=i;while(i<s.Length&&(char.IsDigit(s[i])||s[i]=='.'))i++;
            if(i==start)throw new FormatException("unexpected '"+s[i]+"'");
            return double.Parse(s.Substring(start,i-start),NumberStyles.Float,CultureInfo.InvariantCulture);
        }
    }
}
