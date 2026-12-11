using System;using System.IO;using WhaleDesk;
class LegacyApprovalCheck {static int Main(string[] a){try{var config=SecureFiles.Load<AwayConfig>(a[0],16384);AwayPolicy.Validate(config);File.WriteAllText(a[1],"PASS: previous production program validates the extended approval and retains its original ZZZ scope\n");return 0;}catch(Exception e){File.WriteAllText(a[1],"FAIL: "+e);return 1;}}}
