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
        public static void Touch(ParametricModel model)
        {
            Selection.RemoveWhere(m=>m==null);
            if(!Multi){Selection.Clear();Selection.Add(model);}
            else if(!Selection.Add(model))Selection.Remove(model);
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
        public static string For(ParametricModel model)=>"{\"template\":\""+model.TemplateId+"\",\"values\":"+UI.WorkbenchPanel.ValuesJson(model)+"}";
    }
}
