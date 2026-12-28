using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace WhaleDesk {
 internal static class CloudRoute {
  internal const string TaskName="code-qa",Code="code",Topic="publicTopic";
  // Exact, case-sensitive projection. Never serialize the source object or nested values.
  internal static string Serialize(string task,IDictionary<string,object> input){
   if(task!=TaskName||input==null)throw new ArgumentException();
   var allowed=new Dictionary<string,string>(StringComparer.Ordinal);
   foreach(var pair in input){
    if(pair.Key!=Code&&pair.Key!=Topic)continue;
    string value=pair.Value as string;
    if(String.IsNullOrWhiteSpace(value)||value.Length>8192||
       Regex.IsMatch(value,@"[\\]|[A-Za-z]:/|(?:^|[\s""'(=~.]|/)/[\w.]|[\u202a-\u202e\u2066-\u2069]"))
     throw new ArgumentException();
    allowed.Add(pair.Key,value);
   }
   if(!allowed.ContainsKey(Topic))throw new ArgumentException();
   string payload=new JavaScriptSerializer().Serialize(allowed);
   new UTF8Encoding(false,true).GetByteCount(payload);
   return payload;
  }
 }
}
