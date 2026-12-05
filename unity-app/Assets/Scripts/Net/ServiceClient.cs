using System;
using System.Collections;
using System.Text;
using ParametricVR.Core;
using UnityEngine;
using UnityEngine.Networking;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace ParametricVR.Net
{
    public static class ServiceClient
    {
        public static IEnumerator Call<T>(string method,string route,object body,Action<T> success,Action<string> failure=null,int timeout=90)
        {
            if(BackendClient.Instance==null){failure?.Invoke("Backend not initialized");yield break;}
            using var request=new UnityWebRequest(BackendClient.Instance.baseUrl.TrimEnd('/')+route,method);
            request.downloadHandler=new DownloadHandlerBuffer();request.timeout=timeout;
            if(body!=null){request.uploadHandler=new UploadHandlerRaw(Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(body,new JsonSerializerSettings{NullValueHandling=NullValueHandling.Ignore})));request.SetRequestHeader("Content-Type","application/json");}
            yield return request.SendWebRequest();
            if(request.result!=UnityWebRequest.Result.Success)
            {
                string message=request.error;
                try
                {
                    var detail=JObject.Parse(request.downloadHandler.text)["detail"];
                    if(detail?.Type==JTokenType.String)message=detail.ToString();
                    else if(detail is JArray errors&&errors.Count>0)message="Input rejected: "+errors[0]["msg"];
                }catch(JsonException){}
                AppStatus.Set(message);failure?.Invoke(message);yield break;
            }
            T response=default;string parseError=null;
            try{response=JsonUtility.FromJson<T>(request.downloadHandler.text);}catch(Exception e){parseError="Invalid server response: "+e.Message;}
            if(parseError!=null){AppStatus.Set(parseError);failure?.Invoke(parseError);yield break;}
            success?.Invoke(response);
        }
    }
}
