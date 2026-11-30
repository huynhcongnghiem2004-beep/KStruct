using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using SDK_HD.KStruct.Core.Audit;

int checks=0;
void Check(bool ok,string message) {checks++;if(!ok)throw new Exception("FAIL "+message);}
void Near(double actual,double wanted,string message) =>
    Check(Math.Abs(actual-wanted)<0.00001,message+" expected "+wanted+" got "+actual);
Near(AuditV2Policy.Mm(1),304.8,"foot to mm");
Check(AuditV2Policy.IsPositiveLength(10),"positive length");
Check(!AuditV2Policy.IsPositiveLength(0),"zero length rejected");
Check(!AuditV2Policy.IsPositiveLength(double.PositiveInfinity),"infinite rejected");
Check(AuditV2Policy.IsValidBounds(new[]{0.0,0.0,-500.0},new[]{100.0,200.0,0.0}),"valid bounds");
Check(!AuditV2Policy.IsValidBounds(new[]{100.0,0.0,0.0},new[]{50.0,10.0,10.0}),"inverted bounds");
Check(!AuditV2Policy.IsValidBounds(new[]{double.NaN,0.0,0.0},new[]{1.0,1.0,1.0}),"nan bounds rejected");
Check(AuditV2Policy.Direction(100,0,0)=="X","axis X");
Check(AuditV2Policy.Direction(0,100,0)=="Y","axis Y");
Check(AuditV2Policy.Direction(0,0,-100)=="Z","axis Z");
Check(AuditV2Policy.Direction(100,95,0)=="oblique","oblique");
Check(AuditV2Policy.Direction(double.NaN,0,0)=="unknown","invalid vector");
Check(AuditV2Policy.Layer(700,0,1000)=="top-candidate","top candidate");
Check(AuditV2Policy.Layer(300,0,1000)=="bottom-candidate","bottom candidate");
Check(AuditV2Policy.Layer(500,0,1000)=="unknown","center ambiguous");
Check(AuditV2Policy.HasUniqueOwnershipIds(new[]{"id1","id2"}),"unique ownership IDs");
Check(!AuditV2Policy.HasUniqueOwnershipIds(new[]{"id1","id1"}),"duplicated ID");
Check(!AuditV2Policy.HasUniqueOwnershipIds(new[]{"id1",""}),"empty ID");
Check(AuditOwnershipPolicy.Classify(false,"h","e")=="unverified","no marker");
Check(AuditOwnershipPolicy.Classify(true,"h","h")=="invalid-self-host","self reference");
Check(AuditOwnershipPolicy.Classify(true,"h","e")=="marked-owned","persisted marker");
Check(AuditOwnershipPolicy.Classify(true,default!,"e")=="invalid-marker","malformed marker");
Check(AuditOwnershipPolicy.MatchesHost("hostA","hostA"),"ownership matching");
Check(!AuditOwnershipPolicy.MatchesHost("hostA","hostB"),"ownership mismatching");
Check(AuditOwnershipPolicy.NormalizeRebarRole("Top-X")=="top","top group");
Check(AuditOwnershipPolicy.NormalizeRebarRole("Bottom-Y")=="bottom","bottom group");
Check(AuditOwnershipPolicy.NormalizeRebarRole("SideTies")=="tie","ties");
var obj=new Dictionary<string,object>{
 {"text","Cọc \"D300\"\nline 2"},{"count",15},
 {"bad",double.NaN},{"inf",double.PositiveInfinity},
 {"items",new object[]{null!,1,true,"x"}},
 {"nested",new Dictionary<string,object>{{"id","abc"},{"dimension",300.0}}}
};
string json=AuditV2Policy.Json(obj);
using(var parsed=JsonDocument.Parse(json)) {
    Check(parsed.RootElement.GetProperty("count").GetInt32()==15,"numeric JSON");
    Check(parsed.RootElement.GetProperty("text").GetString()=="Cọc \"D300\"\nline 2","Unicode JSON escape");
    Check(parsed.RootElement.GetProperty("bad").ValueKind==JsonValueKind.Null,"nan to null");
    Check(parsed.RootElement.GetProperty("inf").ValueKind==JsonValueKind.Null,"infinity to null");
    Check(parsed.RootElement.GetProperty("items").GetArrayLength()==4,"array JSON");
}
Check(AuditV2Policy.SafeSegment(new[]{0.0,0.0,0.0},new[]{10.0,20.0,30.0}),"valid segment");
Check(!AuditV2Policy.SafeSegment(new[]{0.0,double.NaN,0.0},new[]{10.0,20.0,30.0}),"nonfinite segment");
// Revit 2024: Single does not expose ArrayLength. Distributed layout does.
Check(!AuditRebarLayoutPolicy.HasArrayLength("Single"),"Single must not access ArrayLength");
Check(!AuditRebarLayoutPolicy.HasArrayLength("single"),"Single case insensitive");
Check(!AuditRebarLayoutPolicy.HasArrayLength("unavailable"),"Missing layout must not access ArrayLength");
Check(!AuditRebarLayoutPolicy.HasArrayLength(null!),"Null layout must not access ArrayLength");
Check(AuditRebarLayoutPolicy.HasArrayLength("FixedNumber"),"FixedNumber distribution");
Check(AuditRebarLayoutPolicy.HasArrayLength("MaximumSpacing"),"MaximumSpacing distribution");
Check(AuditRebarLayoutPolicy.HasArrayLength("NumberWithSpacing"),"NumberWithSpacing distribution");
Check(AuditRebarLayoutPolicy.IsConsistentSingle("Single",1,1),"Single exactly one bar");
Check(!AuditRebarLayoutPolicy.IsConsistentSingle("Single",2,2),"Single multiple positions invalid");
Check(!AuditRebarLayoutPolicy.IsConsistentSingle("Single",1,0),"Single absent bar invalid");
Check(!AuditRebarLayoutPolicy.IsValidArrayLength(double.NaN),"Reject NaN distribution");
Check(!AuditRebarLayoutPolicy.IsValidArrayLength(double.PositiveInfinity),"Reject infinity distribution");
Check(!AuditRebarLayoutPolicy.IsValidArrayLength(-1),"Reject negative distribution");
Check(AuditRebarLayoutPolicy.IsValidArrayLength(0),"Allow zero length edge case for diagnosis");
Check(AuditRebarLayoutPolicy.IsValidArrayLength(8),"Accept positive distribution length");
// Verify successful two-file promotion, failed staging and preservation of prior reports.
var testDir=System.IO.Path.Combine(System.IO.Path.GetTempPath(),"kstruct-audit-v2-"+Guid.NewGuid().ToString("N"));
System.IO.Directory.CreateDirectory(testDir);
try
{
    var outJson=System.IO.Path.Combine(testDir,"model.json");
    var outCsv=System.IO.Path.Combine(testDir,"model.csv");
    System.IO.File.WriteAllText(outJson,"OLD-JSON");
    System.IO.File.WriteAllText(outCsv,"OLD-CSV");
    bool failed=false;
    try
    {
        AuditPairPublisher.Write(outJson,outCsv,(j,c)=>{
            j.Write("{\"schema\":\"test\"}");
            throw new System.IO.IOException("Injected failure before CSV");
        });
    }
    catch(System.IO.IOException){failed=true;}
    Check(failed,"injected output failure");
    Check(System.IO.File.ReadAllText(outJson)=="OLD-JSON","preserve old JSON on staging failure");
    Check(System.IO.File.ReadAllText(outCsv)=="OLD-CSV","preserve old CSV on staging failure");
    AuditPairPublisher.Write(outJson,outCsv,(j,c)=>{
        j.Write("{\"count\":1}");
        c.Write("id\n1\n");
    });
    Check(System.IO.File.ReadAllText(outJson)=="{\"count\":1}","publish JSON successfully");
    Check(System.IO.File.ReadAllText(outCsv).TrimStart('\uFEFF')=="id\n1\n","publish CSV successfully");
    // Second destination cannot be promoted: JSON must roll back to its old value.
    var blockedCsv=System.IO.Path.Combine(testDir,"blocked.csv");
    System.IO.Directory.CreateDirectory(blockedCsv);
    bool promotionFailed=false;
    try
    {
        AuditPairPublisher.Write(outJson,blockedCsv,(j,c)=>{
            j.Write("LATEST-JSON");
            c.Write("LATEST-CSV");
        });
    }
    catch(System.IO.IOException){promotionFailed=true;}
    catch(UnauthorizedAccessException){promotionFailed=true;}
    Check(promotionFailed,"injected second-file promotion failure");
    Check(System.IO.File.ReadAllText(outJson)=="{\"count\":1}","restore original JSON on CSV promotion failure");
    Check(System.IO.Directory.Exists(blockedCsv),"destination folder remains intact");
    Check(System.IO.Directory.GetFiles(testDir,"*.tmp").Length==0,"no leftover staged files");
    Check(System.IO.Directory.GetFiles(testDir,"*.bak").Length==0,"no leftover backup files");
}
finally {System.IO.Directory.Delete(testDir,true);}

var origin=new HostVector3(100,200,300);
Check(HostCoordinateFrame.TryLine(origin,new HostVector3(1100,200,300),out var horizontal),"Horizontal beam frame");
Check(horizontal.Source=="location-curve-straight","Line frame source");
var pLocal=horizontal.ToLocal(new HostVector3(600,300,400));
Near(pLocal[0],500,"Beam local X");
Near(pLocal[1],100,"Beam local Y");
Near(pLocal[2],100,"Beam local Z");
var reconstructed=horizontal.ToWorld(500,100,100);
Near(reconstructed[0],600,"Beam roundtrip X");
Near(reconstructed[1],300,"Beam roundtrip Y");
Near(reconstructed[2],400,"Beam roundtrip Z");
Check(HostCoordinateFrame.TryLine(origin,new HostVector3(100,200,800),out var vertical),"Vertical line frame");
Near(HostVector3.Dot(HostVector3.Cross(vertical.X,vertical.Y),vertical.Z),1,"Right-handed vertical axis");
Check(!HostCoordinateFrame.TryLine(origin,origin,out _),"Reject zero-length beam");
Check(!HostCoordinateFrame.TryLine(new HostVector3(double.NaN,0,0),origin,out _),"Reject invalid origin");
Check(HostCoordinateFrame.TryLine(origin,new HostVector3(1100,900,700),out var sloped),"Sloped frame");
var world=sloped.ToWorld(135.5,-17.3,26.2);
var back=sloped.ToLocal(new HostVector3(world[0],world[1],world[2]));
Near(back[0],135.5,"Sloped roundtrip X");
Near(back[1],-17.3,"Sloped roundtrip Y");
Near(back[2],26.2,"Sloped roundtrip Z");
Check(HostCoordinateFrame.TryInstance(origin,new HostVector3(0,1,0),
    new HostVector3(-1,0,0),new HostVector3(0,0,1),out var rotated),"Rotated column Family frame");

var boxMin=new HostVector3(-200,-200,-500);
var boxMax=new HostVector3(200,200,500);
Check(StructuralJointCandidatePolicy.ValidBox(boxMin,boxMax),"Valid bounding box");
Check(!StructuralJointCandidatePolicy.ValidBox(boxMax,boxMin),"Inverted box rejected");
Check(StructuralJointCandidatePolicy.TrySegmentBox(new HostVector3(0,0,-800),new HostVector3(0,0,800),
    boxMin,boxMax,0,out var tIn,out var tOut),"Segment penetrates box");
Near(tIn,0.1875,"Entry parameter");
Near(tOut,0.8125,"Exit parameter");
Check(StructuralJointCandidatePolicy.TryColumnStackCandidate(
    new HostVector3(-200,-200,0),new HostVector3(200,200,3000),
    new HostVector3(-200,-200,3000),new HostVector3(200,200,6000),
    10,10,out var overlapArea),"Column stack candidate");
Near(overlapArea,160000,"Exact column section overlap area");
Check(HostFaceCandidatePolicy.Orientation(horizontal,new HostVector3(1,0,0))=="+X-face-candidate","Face candidate +X");
Check(HostFaceCandidatePolicy.Orientation(horizontal,new HostVector3(0,1,0))=="+Y-face-candidate","Face candidate +Y");
Check(HostFaceCandidatePolicy.Orientation(horizontal,new HostVector3(0,0,1))=="+Z-face-candidate","Face candidate +Z");
Check(HostFaceCandidatePolicy.Orientation(horizontal,new HostVector3(1,1,0))=="oblique-candidate","Oblique candidate");
Check(HostFaceCandidatePolicy.ValidFaceArea(100),"Valid face area");
Check(!HostFaceCandidatePolicy.ValidFaceArea(0),"Zero face area invalid");

Console.WriteLine("PASS: "+checks+" KStruct Audit V2 policy, serialization, and publication checks.");
