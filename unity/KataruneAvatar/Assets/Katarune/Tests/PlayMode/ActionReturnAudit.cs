using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;
namespace Katarune.Avatar.Tests
{
    public sealed class ActionReturnAudit
    {
        private sealed class Joint
        {
            public Transform target;
            public string group;
            public Quaternion rot;
            public Vector3 pos,scale;
            public void Update()
            {
                rot=target.localRotation;
                pos=target.localPosition;
                scale=target.localScale;
            }
        }
        [UnityTest]
        public IEnumerator CheckPackageReturn()
        {
            var dir=Environment.GetEnvironmentVariable("KATARUNE_PHASE_WORK");
            var path=Environment.GetEnvironmentVariable("KATARUNE_MOTION_AUDIT_OUTPUT");
            if(string.IsNullOrEmpty(path)) Assert.Ignore("Optional motion measurements");
            using var log=new StreamWriter(path,false);
            log.WriteLine("id\tscene\tkey\tmode\tframe\tgroup\tangle\tposition\tscale\trotationTarget\tpositionTarget\tscaleTarget\tblend");
            const float dt=1f/60;
            foreach(var file in Directory.GetFiles(dir,"runtime.json",SearchOption.AllDirectories).OrderBy(s=>s))
            {
                var id=Path.GetFileName(Path.GetDirectoryName(file));
                var package=JsonUtility.FromJson<AvatarCharacterPackage>(File.ReadAllText(file));
                var pack=AssetBundle.LoadFromFile(package.model);
                var root=Object.Instantiate(pack.LoadAsset<GameObject>("character"));
                try
                {
                    root.SetActive(true);
                    var rig=root.GetComponent<OriginalAvatarBinding>();
                    var loading=PackageMotionInstance.PrepareRigAsync(null,package,CancellationToken.None,original:rig);
                    while(!loading.IsCompleted) yield return null;
                    using var motion=loading.GetAwaiter().GetResult();
                    var joints=new Dictionary<Transform,Joint>();
                    foreach(var p in rig.paths.Concat(rig.adjustPaths??Array.Empty<string>()).Distinct())
                    {
                        var target=rig.skeleton.Find(p);
                        var cloth=Regex.IsMatch(p,"Skirt|Coat|Dress|Cape|Hem|Robe|Cloth|Ribbon|Sleeve|Scarf|Apron",RegexOptions.IgnoreCase);
                        joints[target]=new Joint{target=target,group=cloth?"cloth":"aux"};
                    }
                    for(int i=0;i<(int)HumanBodyBones.LastBone;++i)
                    {
                        var h=motion.ControlBone((HumanBodyBones)i);
                        if(h)joints[h]=new Joint{target=h,group="human"};
                    }
                    var sets=joints.Values.GroupBy(j=>j.group).ToDictionary(g=>g.Key,g=>g.ToArray());
                    Debug.Log($"RETURN_AUDIT {id} joints={joints.Count} cloth={sets.GetValueOrDefault("cloth")?.Length} auxPaths={rig.paths.Length} adjustOnly={(rig.adjustPaths??Array.Empty<string>()).Except(rig.paths).Count()}");
                    foreach(var scene in new[]{AvatarSceneType.Stage,AvatarSceneType.World})
                    {
                        motion.SetSceneType(scene);
                        foreach(var key in new[]{"show-01","show-02","entrance","encourage","think","clap"})
                        {
                            var action=motion.AvailableActions.SingleOrDefault(a=>a.Key==key);
                            if(action.Id==null)continue;
                            foreach(var cancel in key=="think" ? new[]{true}:key=="clap" ? new[]{false}:new[]{false,true})
                            {
                                for(int t=0;t<18;t++)motion.Tick(dt);
                                var req=motion.RequestAction(action.Id);
                                Assert.AreEqual(AvatarActionRequestOutcome.Started,req.Outcome,id+" "+key);
                                float duration=action.DurationSeconds;
                                var pre=cancel ? (duration>0f?duration/2f:1.25f) : duration-10.5f*dt;
                                motion.Tick(pre);
                                foreach(var j in joints.Values)j.Update();
                                if(cancel)motion.CancelAction();
                                for(int f=cancel?0:-10;f<=20;f++)
                                {
                                    motion.Tick(dt);
                                    foreach(var (name,list) in sets)
                                    {
                                        float ang=0,dis=0,s=0;
                                        string ra="",pa="",sa="";
                                        foreach(var j in list)
                                        {
                                            var b=j.target;
                                            var angle=Quaternion.Angle(j.rot,b.localRotation);
                                            var delta=(b.localPosition-j.pos).magnitude;
                                            var ds=(b.localScale-j.scale).magnitude;
                                            if(angle>ang){ang=angle;ra=b.name;}
                                            if(delta>dis){dis=delta;pa=b.name;}
                                            if(ds>s){s=ds;sa=b.name;}
                                            j.Update();
                                        }
                                        log.WriteLine(FormattableString.Invariant($"{id}\t{scene}\t{key}\t{(cancel?"cancel":"end")}\t{f}\t{name}\t{ang:F5}\t{dis:F7}\t{s:F7}\t{ra}\t{pa}\t{sa}\t{motion.BodyBlend:F4}"));
                                    }
                                }
                                Assert.IsNull(motion.BodyActionKey,id+" "+scene+" "+key);
                            }
                        }
                    }
                    log.Flush();
                }
                finally {Object.Destroy(root);pack.Unload(false);}
                yield return null;
            }
        }
    }
}
