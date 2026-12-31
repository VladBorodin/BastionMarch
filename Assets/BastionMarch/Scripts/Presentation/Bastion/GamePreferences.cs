using System;
using UnityEngine;
using BastionMarch.Presentation.Localization;

namespace BastionMarch.Presentation
{
    // One profile for all presentation scenes. No preferences in a battle replay or blueprint.
    public static class GamePreferences
    {
        private const string Key="BastionMarch.Display.v1";
        [Serializable]
        private sealed class Profile
        {
            public string language;
            public int zoom=100, pan=100, scale=100, speed=100;
            public bool hints=true, damage=true, autoPause=true, effects=true;
            public int quality=-1, fps=-1, width, height;
            public bool fullscreen;
        }

        private static Profile _active;
        private static Profile Active => _active ??= Load(Application.isBatchMode ? null : PlayerPrefs.GetString(Key));
        public static int Revision { get; private set; }
        public static float ZoomSpeed => Active.zoom/100f;
        public static float PanSpeed => Active.pan/100f;
        public static float Scale => Active.scale/100f;
        public static float Speed => Active.speed/100f;
        public static bool AutoPause => Active.autoPause;
        public static bool Effects => Active.effects;
        public static bool Hints => Active.hints;
        public static bool DamageLabels => Active.damage;
        internal static int Quality => Active.quality<0 ? QualitySettings.GetQualityLevel() : Active.quality;
        internal static int FrameLimit => Active.fps;
        private static bool _started;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetSession()
        {
            _active=null;
            _started=false;
            Revision=0;
        }

        private static Profile Load(string json)
        {
            var p=new Profile();
            if(string.IsNullOrEmpty(json)) return p;
            try { JsonUtility.FromJsonOverwrite(json,p); }
            catch(ArgumentException) { return new Profile(); }
            if(p.language is not ("ru" or "en")) p.language=null;
            p.zoom=Mathf.Clamp(p.zoom,50,200);
            p.pan=Mathf.Clamp(p.pan,50,200);
            p.scale=Mathf.Clamp(p.scale,80,100);
            if(p.speed is not (25 or 50 or 100 or 200 or 400)) p.speed=100;
            if(p.quality<0 || p.quality>=QualitySettings.names.Length) p.quality=-1;
            if(p.fps is not (0 or 30 or 60 or 90 or 120 or 144)) p.fps=-1;
            if(p.width<960 || p.height<540 || p.width>16384 || p.height>16384)
                p.width=p.height=0;
            return p;
        }

        internal static void StartSession()
        {
            if(_started || !BastionTexts.IsReady) return;
            _started=true;
            if(Active.language!=null && Active.language!=BastionTexts.CurrentLanguageCode)
                BastionTexts.TrySetLanguage(Active.language);
            if(Application.isBatchMode) return;
            if(!Application.isEditor && Active.width>0)
                Screen.SetResolution(Active.width,Active.height,Active.fullscreen);
            ApplyRendering();
        }

        private static void ApplyRendering()
        {
            if(Application.isBatchMode || Application.isEditor) return;
            if(Active.quality>=0 && Active.quality!=QualitySettings.GetQualityLevel())
                QualitySettings.SetQualityLevel(Active.quality,true);
            if(Active.fps<0) return;
            QualitySettings.vSyncCount=Active.fps==0 ? 1 : 0;
            Application.targetFrameRate=Active.fps==0 ? -1 : Active.fps;
        }

        private static void Save()
        {
            Revision++;
            if(Application.isBatchMode || !Application.isPlaying || GameInput.InTestProfile) return;
            PlayerPrefs.SetString(Key,JsonUtility.ToJson(Active));
            PlayerPrefs.Save();
        }

        internal static void RememberLanguage(string code)
        {
            if(code is not ("ru" or "en") || Active.language==code) return;
            Active.language=code;
            Save();
        }

        internal static void RememberScreen(int width,int height,bool fullscreen)
        {
            Active.width=width;
            Active.height=height;
            Active.fullscreen=fullscreen;
            Save();
        }

        private static int Next(int current,int dir,params int[] levels)
        {
            int index=Array.IndexOf(levels,current);
            return levels[(Math.Max(0,index)+dir+levels.Length)%levels.Length];
        }

        internal static void Adjust(string id,int dir=1)
        {
            var p=Active;
            switch(id)
            {
                case "zoom": p.zoom=Next(p.zoom,dir,50,75,100,125,150,175,200); break;
                case "pan": p.pan=Next(p.pan,dir,50,75,100,125,150,175,200); break;
                case "scale": p.scale=Next(p.scale,dir,80,85,90,95,100); break;
                case "speed": p.speed=Next(p.speed,dir,25,50,100,200,400); break;
                case "hints": p.hints=!p.hints; break;
                case "damage": p.damage=!p.damage; break;
                case "autoPause": p.autoPause=!p.autoPause; break;
                case "effects": p.effects=!p.effects; break;
                case "quality":
                    var count=QualitySettings.names.Length;
                    p.quality=(Quality+dir+count)%count;
                    ApplyRendering();
                    break;
                case "fps":
                    p.fps=Next(p.fps,dir,0,30,60,90,120,144);
                    p.quality=Quality;
                    ApplyRendering();
                    break;
                default: throw new ArgumentOutOfRangeException(nameof(id));
            }
            Save();
        }

#if UNITY_EDITOR
        public static string ExportForTest()=>JsonUtility.ToJson(Active);
        public static void RestoreForTest(string json)
        {
            _active=Load(json);
            Revision++;
        }
#endif
    }
}
