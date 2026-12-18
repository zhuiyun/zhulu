# Run with pwsh -NoProfile -File unity/Tests/fullscreen-camera.ps1
# Exercise the real view controller against a perspective ray and a flat ground plane.
# fullscreen.ps1 covers the separate calculation of the usable screen rectangle.
$ErrorActionPreference = 'Stop'
$camera = Get-Content -Raw -LiteralPath "$PSScriptRoot/../Assets/Scripts/Presentation/Camera/RtsCameraController.cs"
$probe = @'
using System;
using UnityEngine;
using Numerics = System.Numerics;

namespace UnityEngine
{
    public class MonoBehaviour
    {
        public Transform transform = new Transform();
        private Camera lens;
        public T GetComponent<T>() where T:Camera,new() => (T)(lens ??= new T { transform = transform });
    }
    public class Transform
    {
        public Vector3 position;
        public Quaternion rotation;
        public void SetPositionAndRotation(Vector3 p, Quaternion q) { position=p; rotation=q; }
    }
    public static class Time { public const float unscaledDeltaTime = 1f/60; }
    public static class Screen { public static int width, height; }
    public static class Mathf
    {
        public const float Deg2Rad = MathF.PI / 180;
        public static float Cos(float x) => MathF.Cos(x);
        public static float Lerp(float a,float b,float t) => a+(b-a)*t;
        public static float InverseLerp(float a,float b,float x) => Clamp((x-a)/(b-a),0,1);
        public static float Clamp(float x,float a,float b) => Math.Clamp(x,a,b);
        public static float Repeat(float x,float n) => x-n*MathF.Floor(x/n);
    }
    public record struct Vector2(float x,float y);
    public record struct Rect(float x,float y,float w,float h)
    {
        public float width=>w;
        public float height=>h;
        public Vector2 center=>new Vector2(x+w/2,y+h/2);
        public bool Contains(Vector2 p)=>x<=p.x && p.x<x+w && y<=p.y && p.y<y+h;
    }
    public struct Vector3
    {
        public float x,y,z;
        public Vector3(float x,float y,float z) { this.x=x;this.y=y;this.z=z; }
        public static Vector3 up=>new Vector3(0,1,0);
        public static Vector3 zero=>default;
        public static Vector3 forward=>new Vector3(0,0,1);
        public static Vector3 operator +(Vector3 a, Vector3 b)=>new Vector3(a.x+b.x,a.y+b.y,a.z+b.z);
        public static Vector3 operator -(Vector3 a, Vector3 b)=>new Vector3(a.x-b.x,a.y-b.y,a.z-b.z);
        public static Vector3 operator *(Vector3 a,float f)=>new Vector3(a.x*f,a.y*f,a.z*f);
        public float Length()=>MathF.Sqrt(x*x+y*y+z*z);
    }
    public struct Quaternion
    {
        Numerics.Quaternion value;
        public static Quaternion Euler(float x,float y,float z)=>new Quaternion {
            value=Numerics.Quaternion.CreateFromYawPitchRoll(y*Mathf.Deg2Rad,x*Mathf.Deg2Rad,z*Mathf.Deg2Rad)
        };
        public static Vector3 operator *(Quaternion q,Vector3 p)
        {
            var v=Numerics.Vector3.Transform(new Numerics.Vector3(p.x,p.y,p.z),q.value);
            return new Vector3(v.X,v.Y,v.Z);
        }
    }
    public record struct Ray(Vector3 origin,Vector3 direction)
    {
        public Vector3 GetPoint(float d)=>origin+direction*d;
    }
    public struct Plane
    {
        public Plane(Vector3 normal,Vector3 point)
        {
            if (normal.y!=1 || point.y!=0) throw new Exception("Expected Y=0 plane");
        }
        public bool Raycast(Ray ray,out float distance)
        {
            distance=-ray.origin.y/ray.direction.y;
            return distance>0;
        }
    }
    public enum CameraClearFlags { Skybox, SolidColor }
    public enum ColorSpace { Gamma, Linear }
    public static class QualitySettings { public static ColorSpace activeColorSpace; }
    public record struct Color(float r,float g,float b,float a=1)
    {
        static float Encode(float x) => x<=.0031308f ? 12.92f*x : 1.055f*MathF.Pow(x,1/2.4f)-.055f;
        public Color gamma => new(Encode(r),Encode(g),Encode(b),a);
    }
    public class Camera
    {
        public CameraClearFlags clearFlags;
        public Color backgroundColor;
        public Transform transform;
        public float farClipPlane=500;
        public Ray ScreenPointToRay(Vector2 p)
        {
            float unit = MathF.Tan(30*Mathf.Deg2Rad)/Screen.height;
            var direction=new Vector3((2*p.x-Screen.width)*unit,(2*p.y-Screen.height)*unit,1);
            return new Ray(transform.position,transform.rotation*(direction*(1/direction.Length())));
        }
    }
}
namespace Zhulu.Presentation
{
    internal static class ScreenLayout { public static Rect Current; }

    public static class CameraProbe
    {
        static Vector3 Pick(Camera c,Vector2 p)
        {
            var ray=c.ScreenPointToRay(p);
            if (ray.direction.y>=0) throw new Exception("Ground not visible");
            return ray.GetPoint(-ray.origin.y/ray.direction.y);
        }
        static void Near(Vector3 a, Vector3 b, string label)
        {
            float error=(a-b).Length();
            if (!(error<.001f)) throw new Exception($"{label}: moved {error} units");
        }
        public static void Run()
        {
            var rig=new RtsCameraController();
            var camera=rig.GetComponent<Camera>();
            var enable=typeof(RtsCameraController).GetMethod("OnEnable",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            var fog=new Color(.006f,.012f,.018f);
            foreach(var space in new[]{ColorSpace.Gamma,ColorSpace.Linear})
            {
                // The mobile menu restores the saved clear flags before re-enabling the rig.
                QualitySettings.activeColorSpace=space;
                camera.clearFlags=CameraClearFlags.Skybox;
                camera.backgroundColor=default;
                enable?.Invoke(rig,null);
                if (camera.clearFlags!=CameraClearFlags.SolidColor ||
                    camera.backgroundColor!=(space==ColorSpace.Linear ? fog.gamma : fog))
                    throw new Exception($"Map exterior must match unexplored terrain in {space}");
            }
            Screen.width=2480;
            Screen.height=1800;
            var middle=new Vector2(1240,900);
            var target=new Vector3(84,0,50);
            int cases=0;
            foreach (var safe in new[] {
                new Rect(100,81,2317,1696), new Rect(63,81,1070,1696), new Rect(1340,81,1077,1696),
                new Rect(63,81,2354,790), new Rect(63,935,2354,842)
            })
            {
                ScreenLayout.Current=safe;
                var focus=safe.Contains(middle)?middle:safe.center;
                foreach(bool watching in new[]{false,true})
                foreach(int side in new[]{0,1})
                {
                    rig.ResetView(side,watching);
                    Near(Pick(camera,focus),rig.Pivot,"ResetView");
                    var initial=rig.CaptureView();
                    rig.ToggleOverview();
                    Near(Pick(camera,focus),target,"Overview");
                    var overview=rig.CaptureView();
                    rig.Yaw=127;
                    rig.Focus(new Vector3(30,0,14),29);
                    rig.ToggleOverview();
                    rig.RestoreView(overview);
                    rig.ToggleOverview();
                    Near(Pick(camera,focus),initial.Pivot,"Return from overview after a front visit");
                    if (rig.Yaw!=initial.Yaw || rig.Distance!=initial.Distance)
                        throw new Exception("Lost camera rotation or zoom before overview");
                    foreach (float distance in new[]{10f,48f,95f,155f})
                    foreach (float yaw in new[]{0f,90f,195f,350f})
                    {
                        rig.Yaw=yaw;
                        rig.Focus(target,distance);
                        Near(Pick(camera,focus),target,"Focus");
                        var from=new Vector2(focus.x+70,focus.y-100);
                        var to=new Vector2(focus.x+39,focus.y-80);
                        var anchor=Pick(camera,from);
                        rig.TransformView(camera,from,to,.83f,34);
                        Near(Pick(camera,to),anchor,"Pinch/rotate");
                        Near(Pick(camera,focus),rig.Pivot,"Focal point");
                        cases++;
                    }
                }
            }
            Console.WriteLine($"PASS map exterior, camera focus, picking, pinch and rotation across {cases} poses (perspective stand-in)");
        }
    }
}
'@
Add-Type -TypeDefinition ($probe + "`n" + $camera.Replace('using UnityEngine;',''))
[Zhulu.Presentation.CameraProbe]::Run()
