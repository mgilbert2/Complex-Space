using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

[InitializeOnLoad]
public static class BeachPlayCheck
{
    const string Key="Beach.PlayCheck";
    static int stage, frames;
    static readonly List<string> errors=new List<string>();
    static readonly List<string> results=new List<string>();
    static double deadline;
    static BeachPuzzle puzzle;
    static GyroVector initial;

    static BeachPlayCheck()
    {
        if(SessionState.GetBool(Key,false)) deadline=EditorApplication.timeSinceStartup+55;
        EditorApplication.update+=Tick;
        EditorApplication.playModeStateChanged+=state=>{
            if(state==PlayModeStateChange.EnteredEditMode && SessionState.GetBool("Beach.ReopenAfterCheck",false))
            {SessionState.SetBool("Beach.ReopenAfterCheck",false);BeachSceneBuilder.Open();}
        };
        Application.logMessageReceived+=(message,trace,type)=>{
            if(SessionState.GetBool(Key,false) && (type==LogType.Error || type==LogType.Exception || type==LogType.Assert)) errors.Add(message);
        };
    }

    public static void Run()
    {
        stage=0;frames=0;errors.Clear();results.Clear();deadline=EditorApplication.timeSinceStartup+55;
        EditorSceneManager.OpenScene(BeachSceneBuilder.ScenePath);
        SessionState.SetBool(Key,true);
        EditorApplication.isPlaying=true;
    }

    public static void RunInOpenEditor()
    {
        SessionState.SetBool("Beach.CheckKeepOpen",true);Run();
    }

    static void Check(bool success,string detail)
    {
        if(!success) throw new Exception(detail);
        results.Add("PASS: "+detail);
    }

    static void Tick()
    {
        if(!SessionState.GetBool(Key,false)) return;
        if(deadline>0 && EditorApplication.timeSinceStartup>deadline) {Finish("Play check timed out");return;}
        if(!EditorApplication.isPlaying || EditorApplication.isCompiling) return;
        frames++;
        try
        {
            if(stage==0 && frames>=35)
            {
                puzzle=UnityEngine.Object.FindFirstObjectByType<BeachPuzzle>();
                Check(puzzle!=null,"Puzzle loaded in Play Mode");
                Check(!puzzle.world.umbrella && GameObject.Find("Floating treasure arrow"),"Umbrella removed and non-colliding floating arrow installed");
                Check(!puzzle.solved,"Starting orientation is unsolved");
                int missing=0,npcs=0;
                foreach(var go in UnityEngine.Object.FindObjectsByType<GameObject>(FindObjectsInactive.Include,FindObjectsSortMode.None))
                {
                    missing+=GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(go);
                    if(go.name.ToLowerInvariant().Contains("npc")) npcs++;
                }
                Check(missing==0,"No missing scripts"); Check(npcs==0,"No NPCs");
                var sand=GameObject.Find("Beach — treasure area only").GetComponent<MeshFilter>().sharedMesh;
                Check(sand.bounds.size.x>13.8f && sand.bounds.size.z>9.5f,"Beach is larger and substantially wider");
                Check(sand.bounds.max.y<.09f,"Embedded shovels and loose props have been removed from the sand mesh");
                Check(puzzle.chest.GetComponent<MeshFilter>().sharedMesh.bounds.size.x<.3f,"Chest retains its original mesh size");
                Check(Mathf.Abs(puzzle.player.height-BeachWorld.PlayerHeight*HM.KLEIN_V/.5774f)<1e-6f,"Player proportions match the expanded curved-space chart");
                Check(HM.K==-1 && HM.UseRadialChart && Shader.GetGlobalFloat("_Enable")>.5f && Shader.GetGlobalFloat("_BeachRadialChart")>.5f,"Hyperbolic movement and rendering are enabled in Play Mode");
                var start=BeachWorld.PoseAt(new Vector3(-.5f,0,-.5f),Quaternion.identity);var loop=start;
                foreach(var point in new[]{new Vector3(.5f,0,-.5f),new Vector3(.5f,0,.5f),new Vector3(-.5f,0,.5f),new Vector3(-.5f,0,-.5f)})
                    loop=BeachPuzzle.TransportTo(loop,HM.UnitToPoincare(point,true));
                float loopAngle=Quaternion.Angle(start.gyr,loop.gyr);
                Check(Vector3.Distance(start.Point(),loop.Point())<.0001f && loopAngle>8,"Restored local curvature: closed loop rotates the frame by "+loopAngle+" degrees");
                Check(GameObject.Find("Red and white lighthouse") && GameObject.Find("Red sailboat offshore") && GameObject.Find("Floating treasure arrow"),"Lighthouse, sailboat, and floating treasure arrow are present");
                Check(!BeachFootprint.Contains(GameObject.Find("Red sailboat offshore").transform.position),"Sailboat remains offshore beyond the expanded land");
                Check(RenderSettings.skybox && Camera.main.fieldOfView>=78,"Coastal sky and wide game view are configured");
                Check(!ShaderUtil.ShaderHasError(Shader.Find("Beach/Hyperbolic Ocean")),"Animated hyperbolic ocean shader compiles");
                foreach(var unit in new[]{new Vector3(4,0,.7f),new Vector3(-3.8f,0,1.9f),new Vector3(.4f,.3f,.2f)})
                    Check(Vector3.Distance(unit,HM.PoincareToUnit(HM.UnitToPoincare(unit,true),true))<.003f,"Radial chart round trip at "+unit);
                foreach(var filter in UnityEngine.Object.FindObjectsByType<MeshFilter>(FindObjectsSortMode.None))
                {
                    if(!filter.GetComponentInParent<HyperObject>())continue;
                    foreach(var vertex in filter.sharedMesh.vertices)
                    {
                        Vector3 point=HM.UnitToPoincare(filter.transform.TransformPoint(vertex),true);
                        if(float.IsNaN(point.sqrMagnitude) || float.IsInfinity(point.sqrMagnitude) || point.sqrMagnitude>=1)
                            throw new Exception("A mesh vertex exceeds the curved-space chart: "+filter.name);
                    }
                }
                Check(true,"Expanded meshes stay finite and inside the curved-space chart");
                Check(BeachFootprint.Contains(puzzle.world.chestStart,BeachFootprint.ChestClearance),"Chest starts inside the tapered beach");
                Check(BeachFootprint.Contains(puzzle.hole.position,BeachFootprint.ChestClearance),"Treasure hole stays inside the tapered beach");
                Check(BeachFootprint.Contains(HM.PoincareToUnit(puzzle.player.startHyper,true),.12f),"Player starts inside the tapered beach");
                Check(BeachFootprint.Contains(new Vector3(5,0,1),.12f) &&
                    BeachFootprint.Contains(new Vector3(-4.5f,0,4f),.12f),
                    "New eastern and northwestern walking areas are inside the expanded beach");
                initial=puzzle.chest.localGV;
                HyperObject.worldGV=new GyroVector(-HM.UnitToPoincare(new Vector3(.1f,0,-.7f),true));
                puzzle.chest.UpdateCollisions();
                puzzle.player.inputDelta=Vector3.forward*.001f;
                puzzle.OnPreCollide(puzzle.player);
                Check(puzzle.pushCount==0,"Chest cannot be pushed from a distance");
                CheckContinuousPush(Vector3.forward);
                CheckContinuousPush(Vector3.back);
                CheckContinuousPush(Vector3.right);
                CheckContinuousPush(Vector3.left);
                puzzle.ResetPuzzle();
                Check(Vector3.Distance(initial.Point(),puzzle.chest.localGV.Point())<1e-6f,"Reset restores the chest position");
                var coast = GameObject.Find("Distant coastal palms");
                Check(coast && coast.transform.childCount == 14,"Fourteen additional coastal palms cue the curved horizon");
                foreach (Transform palm in coast.transform)
                    Check(BeachFootprint.Contains(palm.position, .15f),"Coastal palm grounded on sand: " + palm.name);
                CheckTriangleBroadPhase();
                var goal=BeachWorld.PoseAt(puzzle.hole.position,puzzle.hole.rotation);
                var best=initial; float bestError=360; int bestLoops=0; float bestInset=0;
                for(int n=0;n<600;n++)
                {
                    float inset=.19f+n*.0003f*BeachFootprint.LayoutScale;
                    var corners=new List<Vector3>();
                    foreach(var p in BeachFootprint.Offset(-inset))
                        if(BeachFootprint.Contains(p,BeachFootprint.ChestClearance+.005f)) corners.Add(new Vector3(p.x,0,p.y));
                    if(corners.Count<4)continue;
                    bool valid=true;
                    for(int j=0;j<corners.Count && valid;j++)for(int sample=0;sample<=12;sample++)
                        if(!BeachFootprint.Contains(Vector3.Lerp(corners[j],corners[(j+1)%corners.Count],sample/12f),BeachFootprint.ChestClearance)) {valid=false;break;}
                    if(!valid)continue;
                    var dense=new List<Vector3>();
                    for(int j=0;j<corners.Count;j++)
                    {
                        var a=corners[j];var b=corners[(j+1)%corners.Count];int segments=Mathf.Max(1,Mathf.CeilToInt(Vector3.Distance(a,b)/.16f));
                        for(int k=0;k<segments;k++)dense.Add(Vector3.Lerp(a,b,(float)k/segments));
                    }
                    corners=dense;
                    for(int direction=0;direction<2;direction++)
                    {
                        if(direction==1)corners.Reverse();
                        var candidate=BeachPuzzle.TransportTo(initial,HM.UnitToPoincare(corners[0],true));
                        for(int loops=1;loops<=8;loops++)
                        {
                            for(int j=1;j<=corners.Count;j++)candidate=BeachPuzzle.TransportTo(candidate,HM.UnitToPoincare(corners[j%corners.Count],true));
                            var atGoal=BeachPuzzle.TransportTo(candidate,goal.Point());
                            float angle=Quaternion.Angle((atGoal-goal).gyr,Quaternion.identity);
                            if(angle<bestError){bestError=angle;best=atGoal;bestLoops=loops;bestInset=inset;}
                        }
                    }
                }
                Check(bestError<1,"Puzzle solvable inside the sketched shoreline: "+bestLoops+" loop(s), clearance "+bestInset+", error "+bestError+" degrees");
                puzzle.chest.localGV=BeachPuzzle.TransportTo(goal,HM.UnitToPoincare(puzzle.hole.position-Vector3.forward*.15f,true));
                HyperObject.worldGV=new GyroVector(-HM.UnitToPoincare(puzzle.hole.position-Vector3.forward*.5f,true));
                for(int step=0;step<650 && !puzzle.solved;step++)
                {
                    StepWalk(Vector3.forward*.0006f);
                    puzzle.SendMessage("Update");
                }
                Check(puzzle.solved,"Contact-based pushing delivers the aligned chest into the hole");
                stage=1;frames=0;
            }
            else if(stage==1 && frames>=8)
            {
                Check(puzzle.solved,"Position and orientation alignment completes the puzzle");
                Check(!puzzle.chest.GetComponent<WarpCollider>().enabled,"Falling chest has no lingering collision box");
                Check(puzzle.chest.transform.localPosition.y<0,"Completed chest sinks into its hole");
                puzzle.ResetPuzzle();
                HyperObject.worldGV=new GyroVector(-puzzle.player.startHyper);
                puzzle.player.velocity=Vector3.zero;
                stage=2; frames=0;
            }
            else if(stage==2 && frames>=8)
            {
                Check(!puzzle.solved && puzzle.pushCount==0,"Reset clears completion and allows another attempt");
                Check(puzzle.chest.GetComponent<WarpCollider>().enabled,"Reset restores the fitted chest collider");
                Check(errors.Count==0,"No runtime errors");
                BeachSceneBuilder.Render(Camera.main,"../BeachGameplay.png");
                Finish(null);
            }
        }
        catch(Exception ex){Finish(ex.ToString());}
    }

    // Exercise the same collision resolution and continuous world motion as Player.Update.
    static void StepWalk(Vector3 delta)
    {
        foreach(var ho in UnityEngine.Object.FindObjectsByType<HyperObject>(FindObjectsSortMode.None)) ho.UpdateCollisions();
        puzzle.player.inputDelta=delta;
        puzzle.OnPreCollide(puzzle.player);
        var hit=puzzle.player.IteratedCollide(puzzle.player.inputDelta,puzzle.player.CollisionRadius(),2);
        var movement=hit.displacement*.9f;
        movement.y=0;
        var world=HyperObject.worldGVD;
        world-=(Vector3D)movement;
        world.vec.y=0;
        world.AlignUpVector();
        HyperObject.worldGVD=world;
        puzzle.player.isPushing=false;
    }

    static void CheckContinuousPush(Vector3 direction)
    {
        puzzle.ResetPuzzle();
        HyperObject.worldGV=new GyroVector(-HM.UnitToPoincare(puzzle.world.chestStart-direction*.65f,true));
        int touchingFrames=0;
        for(int step=0;step<350;step++)
        {
            int before=puzzle.pushCount;
            Vector3 point=puzzle.chest.localGV.Point();
            StepWalk(direction*.0006f);
            if(puzzle.pushCount>before)
            {
                touchingFrames++;
                puzzle.chest.UpdateCollisions();
                float distance=float.PositiveInfinity;
                Vector3 body=puzzle.player.BodyCollisionPoint();
                Vector3 head=puzzle.player.HeadCollisionPoint();
                var group=WCollider.AllColliders[puzzle.chest.GetComponent<WarpCollider>().groupIx];
                foreach(var surface in group.colliders)
                {
                    distance=Mathf.Min(distance,Vector3.Distance(body,surface.ClosestPoint(body)));
                    distance=Mathf.Min(distance,Vector3.Distance(head,surface.ClosestPoint(head)));
                }
                CheckContact(Mathf.Abs(distance-puzzle.player.CollisionRadius())<.0003f,
                    "Contact gap/overlap after push: " + (distance-puzzle.player.CollisionRadius()));
                CheckContact(Vector3.Distance(point,puzzle.chest.localGV.Point())<.001f,"Chest jumped ahead of the player");
            }
        }
        Check(touchingFrames>50,"Continuous approach and sustained face contact from " + direction + ": " + touchingFrames + " frames; player=" + HM.PoincareToUnit((-HyperObject.worldGV).Point(),true) + "; chest=" + HM.PoincareToUnit(puzzle.chest.localGV.Point(),true));
        if (direction == Vector3.forward)
        {
            foreach(var ho in UnityEngine.Object.FindObjectsByType<HyperObject>(FindObjectsSortMode.None)) ho.SendMessage("LateUpdate");
            BeachSceneBuilder.Render(Camera.main,"../BeachContact.png");
        }
        int pushes=puzzle.pushCount;
        for(int step=0;step<25;step++) StepWalk(-direction*.0006f);
        Check(puzzle.pushCount==pushes,"Retreat does not pull the chest from " + direction);
    }

    static void CheckContact(bool success,string message)
    {
        if(!success) throw new Exception(message);
    }

    static void CheckTriangleBroadPhase()
    {
        var triangle=new TriangleWCollider(true,new Vector3(-1,0,0),new Vector3(1,0,0),new Vector3(.9f,.02f,.01f));
        triangle.UpdateHyperbolic(GyroVector.identity);
        foreach(var corner in new[]{triangle.p1,triangle.p2,triangle.p3})
            CheckContact(triangle.DE(corner)<=.000001f,"Triangle broad phase excludes a vertex");
        Check(true,"Triangle broad phase encloses all corners of an asymmetric triangle");
    }

    static void Finish(string failure)
    {
        SessionState.SetBool(Key,false);
        string report=string.Join("\n",results)+"\n"+(failure==null?"PLAY CHECK PASSED":"FAILED: "+failure)+"\n"+string.Join("\n",errors);
        File.WriteAllText("../PlayCheck.txt",report); Debug.Log("[BeachPlayCheck] "+report);
        if(SessionState.GetBool("Beach.CheckKeepOpen",false))
        {
            SessionState.SetBool("Beach.CheckKeepOpen",false);SessionState.SetBool("Beach.ReopenAfterCheck",true);
            EditorApplication.isPlaying=false;
        }
        else EditorApplication.Exit(failure==null?0:1);
    }
}
