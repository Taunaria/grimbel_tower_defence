using System;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using static Grimbel.Map.Words;
using MenuPage = Grimbel.Map.MenuFlow.Page;

namespace Grimbel.Map
{
    internal sealed partial class MissionHud
    {
        internal WorkshopSettings Settings { get; private set; }
        WorkshopSettings defaults, pendingSettings;
        int category, binding, conflict;
        bool advanced;
        string errorKey;
        double deadline;
        FullScreenMode previousMode;
        int restoreAttempts;
        double retryAt;

        // A platform can finish its fullscreen animation after the resize request.
        // Reapply the window dimensions once the old mode becomes active.
        void CheckDisplayRestore()
        {
            if (restoreAttempts==0) return;
            if (Screen.width==Settings.width && Screen.height==Settings.height && Screen.fullScreenMode==previousMode)
            {
                restoreAttempts=0;
                return;
            }
            // A background Mac window may not accept a mode change until focus returns.
            if (!Application.isFocused || Time.realtimeSinceStartupAsDouble<retryAt) return;
#if GRIMBEL_PLAYTEST
            Debug.Log($"M6 restoring {Screen.width}x{Screen.height} {Screen.fullScreenMode} to {Settings.width}x{Settings.height} {previousMode}");
#endif
            if (--restoreAttempts==0)
            {
                if (pendingSettings!=null) errorKey="settings.restoreFailed";
                return;
            }
            RequestOriginalDisplay();
            retryAt=Time.realtimeSinceStartupAsDouble+.75;
        }
        AudioSource sample;
        AudioClip sampleClip;
        Vector2Int[] resolutions;
        static readonly string[] Actions={"workshopBar.trench","workshopBar.wall","workshopBar.ballista",
            "workshopKeys.watchtower","settings.next"};
        string Shortcut(int i) => WorkshopSettings.KeyName(Settings.bindings[i]);
        string DraftKey(int i) => WorkshopSettings.KeyName(pendingSettings.bindings[i]);

        void LoadSettings()
        {
            defaults=WorkshopSettings.Defaults();
            Settings=WorkshopSettings.Load(defaults);
            if (Application.isPlaying)
            {
                if (!Isolated && !Settings.SameDisplay(defaults))
                {
                    if (Screen.resolutions.Any(r=>r.width==Settings.width && r.height==Settings.height))
                        Screen.SetResolution(Settings.width,Settings.height,Settings.full);
                    else Settings.CopyDisplay(defaults);
                }
                ApplyLocal();
            }
        }

        void ApplyLocal()
        {
            menuSize=Settings.size;
            Speech=Settings.speech;
            Reduced=Settings.reduced;
            EffectLevel=Settings.effects;
            PreviewLanguage(Settings.language);
            if (QualitySettings.GetQualityLevel()!=Settings.quality)
                QualitySettings.SetQualityLevel(Settings.quality);
            QualitySettings.vSyncCount=Settings.sync;
            Application.targetFrameRate=Settings.fps;
            if (camera.TryGetComponent<UniversalAdditionalCameraData>(out var data))
            {
                if (canvas) GraphicsOptions(data);
                data.renderShadows=Settings.shadows;
                data.antialiasing=Settings.aa ? AntialiasingMode.SubpixelMorphologicalAntiAliasing : AntialiasingMode.None;
            }
        }

        void OpenSettings()
        {
            Settings.language=Current.Language;
            Settings.width=Screen.width;
            Settings.height=Screen.height;
            Settings.full=Screen.fullScreen;
            previousMode=Screen.fullScreenMode;
            Settings.speech=Speech;
            Settings.reduced=Reduced;
            Settings.effects=EffectLevel;
            Settings.size=menuSize;
            pendingSettings=Settings.Copy();
            resolutions=Screen.resolutions.Where(r=>r.width>=1280 && r.height>=720)
                .Select(r=>new Vector2Int(r.width,r.height))
                .Append(new Vector2Int(Screen.width,Screen.height)).Distinct().OrderBy(r=>r.x).ThenBy(r=>r.y).ToArray();
            category=0;
            advanced=false;
            errorKey=null;
            PushMenu(MenuPage.Settings,"cat0","cat0");
        }

        void CancelSettings()
        {
            if (pendingSettings==null) return;
            if (flow.Open && flow.Top==MenuPage.Display) RestoreDisplay();
            PreviewLanguage(Settings.language);
            if (sample) sample.Stop();
            pendingSettings=null;
        }

        void RequestOriginalDisplay()
        {
            if (Screen.fullScreenMode!=previousMode)
                Screen.fullScreenMode=previousMode;
            else
                Screen.SetResolution(Settings.width,Settings.height,previousMode);
        }

        void RestoreDisplay()
        {
            RequestOriginalDisplay();
            restoreAttempts=5;
            retryAt=Time.realtimeSinceStartupAsDouble+.55;
            pendingSettings.CopyDisplay(Settings);
        }

        bool BackSettings()
        {
            errorKey=null;
            if (flow.Top==MenuPage.Display) RestoreDisplay();
            if (flow.Top!=MenuPage.Settings) return false;
            if (JsonUtility.ToJson(pendingSettings)!=JsonUtility.ToJson(Settings))
            {
                PushMenu(MenuPage.Discard,"cancel");
                return true;
            }
            CancelSettings();
            return false;
        }

        void ApplySettings()
        {
            CheckDisplayRestore();
            if (restoreAttempts!=0) return;
            if (!Settings.SameDisplay(pendingSettings))
            {
                Screen.SetResolution(pendingSettings.width,pendingSettings.height,pendingSettings.full);
                deadline=Time.realtimeSinceStartupAsDouble+15;
                PushMenu(MenuPage.Display,"cancel");
            }
            else CommitSettings();
        }

        void CommitSettings()
        {
            if (flow.Top==MenuPage.Display && Time.realtimeSinceStartupAsDouble>=deadline) { BackMenu(); return; }
            try { pendingSettings.Save(); }
            catch (Exception ex) when (ex is PlayerPrefsException or IOException or UnauthorizedAccessException)
            {
                if (flow.Top==MenuPage.Display) BackMenu();
                errorKey="settings.failed";
                return;
            }
            Settings=pendingSettings;
            pendingSettings=null;
            if (sample) sample.Stop();
            ApplyLocal();
            if (flow.Top==MenuPage.Display) BackMenu();
            BackMenu();
        }

        void TestSound()
        {
            if (!sample)
            {
                sample=canvas.gameObject.AddComponent<AudioSource>();
                sample.ignoreListenerPause=true;
                sample.playOnAwake=false;
                sample.clip=sampleClip=MissionAudio.Sample();
            }
            sample.Stop();
            sample.volume=pendingSettings.Gain;
            if (sample.volume>0) sample.Play();
        }

        bool ReadSettings(Func<KeyCode,bool> down)
        {
            if (flow.Top==MenuPage.Display && Time.realtimeSinceStartupAsDouble>=deadline)
            {
                BackMenu();
                return true;
            }
            if (flow.Top!=MenuPage.Bind || down(KeyCode.Escape)) return false;
            foreach (var key in WorkshopSettings.Bindable)
            {
                if (!down(key)) continue;
                conflict=Array.IndexOf(pendingSettings.bindings,key);
                BackMenu();
                if (conflict<0) pendingSettings.bindings[binding]=key;
                else if (conflict!=binding) PushMenu(MenuPage.Conflict,"cancel");
                return true;
            }
            if (UnityEngine.Input.anyKeyDown && !UnityEngine.Input.GetMouseButtonDown(0))
                errorKey="settings.reserved";
            return true;
        }

        void ConfirmSettingsDialog()
        {
            if (flow.Top==MenuPage.Display) { CommitSettings(); return; }
            if (flow.Top==MenuPage.Conflict)
            {
                var keys=pendingSettings.bindings;
                (keys[binding],keys[conflict])=(keys[conflict],keys[binding]);
                BackMenu();
                return;
            }
            BackMenu();
            CancelSettings();
            BackMenu();
        }
    }
}
