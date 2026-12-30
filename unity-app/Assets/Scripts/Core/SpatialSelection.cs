using System.Collections.Generic;
using System.Linq;
using ParametricVR.Parametric;
using UnityEngine;

namespace ParametricVR.Core
{
    public static class SpatialSelection
    {
        public static bool Multi;
        static readonly HashSet<ParametricModel> Selection=new HashSet<ParametricModel>();
        /// <summary>
        /// Programmatic selection (grab, push/pull, new part) only adds in multi-select;
        /// toggling a member out happens only on an explicit pointer touch, otherwise
        /// grabbing a selected group removed the grabbed part from its own group.
        /// </summary>
        public static void Touch(ParametricModel model,bool toggle=false)
        {
            Selection.RemoveWhere(m=>m==null);
            if(!Multi){Selection.Clear();Selection.Add(model);}
            else if(!Selection.Add(model)&&toggle)Selection.Remove(model);
        }
        public static bool Contains(ParametricModel model)=>Selection.Contains(model);
        /// <summary>Empty the multi-selection.</summary>
        public static void Clear(){Selection.Clear();}
        /// <summary>The selected parts (one unless multi-select is on).</summary>
        public static ParametricModel[] SelectedParts()
        {
            Selection.RemoveWhere(m=>m==null);
            var list=Selection.Where(m=>m.gameObject.activeInHierarchy).ToList();
            var current=ParametricModel.Selected;if(list.Count==0&&current!=null)list.Add(current);
            return list.ToArray();
        }
        /// <summary>Selects every part like the selected one (same library part and sizes, or same template and values) for moving or grouping together.</summary>
        public static void SelectSimilar()
        {
            var selected=ParametricModel.Selected;if(selected==null){AppStatus.Set("Select a part first");return;}
            string Key(ParametricModel m)=>(string.IsNullOrEmpty(m.LibraryKind)?m.TemplateId+"|"+m.HardwareId:m.LibraryKind)+"|"+string.Join(",",m.Params.parameters.Where(p=>!p.name.StartsWith("op")).Select(p=>p.name+"="+p.value.ToString("0.###")));
            string key=Key(selected);var similar=Object.FindObjectsByType<ParametricModel>(FindObjectsSortMode.None).Where(m=>Key(m)==key).ToArray();
            Multi=true;Selection.Clear();foreach(var m in similar)Selection.Add(m);selected.Select();
            AppStatus.Set(similar.Length+" matching part"+(similar.Length==1?"":"s")+" selected · Group to move them together");
        }
        public static ParametricModel[] Members(ParametricModel model)
        {
            if(!string.IsNullOrEmpty(model.GroupId))return Object.FindObjectsByType<ParametricModel>(FindObjectsSortMode.None).Where(m=>m.GroupId==model.GroupId).ToArray();
            return Multi&&Selection.Contains(model)?Selection.Where(m=>m!=null).ToArray():new[]{model};
        }
        public static void Group()
        {
            var selected=ParametricModel.Selected;if(selected==null)return;
            Selection.RemoveWhere(m=>m==null);WorkspaceHistory.Record();
            if(Selection.Count<2)
            {foreach(var m in Members(selected))m.GroupId="";AppStatus.Set("Group released; mechanical mates remain independent");return;}
            string id=System.Guid.NewGuid().ToString("N");foreach(var model in Selection)model.GroupId=id;
            AppStatus.Set("Selection grouped for handling; grouping does not create a mechanical joint");
        }
    }
    public static class LocalCadRequest
    {
        // Templates with an exact-solid counterpart in backend/app/local_cad.py.
        static readonly HashSet<string> BackendTemplates=new HashSet<string>{"box","cylinder","tube","hex_prism","wine_glass","spur_gear","sphere","cone","pyramid","wedge","torus"};
        /// <summary>Request body for /models/local, or null when the part has no exact-solid adapter.</summary>
        public static string For(ParametricModel model)
        {
            if(model==null||model.IsRemote||string.IsNullOrEmpty(model.TemplateId)||!BackendTemplates.Contains(model.TemplateId))return null;
            return "{\"template\":\""+model.TemplateId+"\",\"values\":"+UI.WorkbenchPanel.ValuesJson(model)+"}";
        }
    }
}
