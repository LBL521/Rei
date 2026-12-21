using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Forms=System.Windows.Forms;

namespace Shelf.Edge
{
    internal sealed partial class EdgeApp
    {
        // Watch only the Explorer UI thread hosting the actual desktop list.
        // The normal guard still checks for a new shell instance or a lost event.
        delegate void VisibilityEvent(IntPtr hook,uint kind,IntPtr window,int obj,int child,uint thread,uint time);
        [DllImport("user32.dll")] static extern IntPtr SetWinEventHook(uint first,uint last,IntPtr module,
            VisibilityEvent handler,uint owner,uint thread,uint flags);
        [DllImport("user32.dll")] static extern bool UnhookWinEvent(IntPtr hook);
        [DllImport("user32.dll")] static extern IntPtr GetParent(IntPtr window);
        [DllImport("user32.dll",EntryPoint="SystemParametersInfoW")]
        static extern bool ReadAnimation(uint action,uint parameter,out int enabled,uint flags);
        IntPtr visibilityHook,visibilityList,visibilityView,geometryHook;
#if !EDGE_PROBE
        VisibilityEvent visibilityEvent;
#endif
        bool visibilityQueued,geometryQueued;
#if !EDGE_PROBE
        bool watchNative;
        IntPtr lastShellList;
#endif
        void WatchVisibility(IntPtr host)
        {
#if !EDGE_PROBE
            var list=host==IntPtr.Zero?IntPtr.Zero:Desktop.ListFor(host);
            if(list==visibilityList&&visibilityHook!=IntPtr.Zero&&prefs.NativeIcons==watchNative)return;
            if(prefs.NativeIcons&&list!=IntPtr.Zero&&lastShellList!=IntPtr.Zero&&list!=lastShellList&&geometryKnown){
                // A restarted shell can recreate its desktop view between two
                // polls, without changing the working area or monitor count.
                geometryVersion++;geometryKnown=false;fitFailures=0;
                QueueFit(350);Status("explorer-view-changed");
            }
            if(list!=IntPtr.Zero)lastShellList=list;
            StopVisibilityEvents();
            if(list!=IntPtr.Zero){
                uint owner;
                uint thread=GetWindowThreadProcessId(list,out owner);
                if(owner!=0&&thread!=0){
                    visibilityList=list;visibilityView=GetParent(list);
                    if(visibilityEvent==null)visibilityEvent=OnDesktopVisibility;
                    visibilityHook=SetWinEventHook(0x8002,0x8003,IntPtr.Zero,visibilityEvent,owner,thread,2);
                    watchNative=prefs.NativeIcons;
                    if(prefs.NativeIcons)geometryHook=SetWinEventHook(0x800b,0x800b,IntPtr.Zero,visibilityEvent,owner,thread,2);
                }
            }
            // Avoid a delayed response even where accessibility events are unavailable.
            int interval=visibilityHook==IntPtr.Zero&&list!=IntPtr.Zero?65:prefs.NativeIcons?600:330;
            if(guard.Interval!=interval)guard.Interval=interval;
#endif
        }
        void StopVisibilityEvents()
        {
            if(visibilityHook!=IntPtr.Zero)UnhookWinEvent(visibilityHook);
            if(geometryHook!=IntPtr.Zero)UnhookWinEvent(geometryHook);
            geometryHook=visibilityHook=visibilityList=visibilityView=IntPtr.Zero;
        }
        void OnDesktopVisibility(IntPtr hook,uint kind,IntPtr window,int obj,int child,uint thread,uint time)
        {
            if(!ended&&hook==geometryHook&&kind==0x800b){
                if(!geometryQueued&&window==visibilityList&&(obj==0||obj==-4)){
                    geometryQueued=true;
                    Post(delegate{geometryQueued=false;QueueFit(360);});
                }
                return;
            }
            if(ended||hook!=visibilityHook||obj!=0||child!=0||visibilityQueued||
               (window!=visibilityList&&window!=visibilityView))return;
            // Never call back into the shell in the accessibility callback.
            visibilityQueued=true;
            Post(delegate{visibilityQueued=false;Sync();});
        }

        Forms.Timer fadeTimer;
        byte fadeLevel=255,fadeStart,fadeTarget=255;
        long fadeStamp;
        double fadeDuration;
        bool blendUnavailable;
        bool CanFade()
        {
            int on;
            return !test&&!blendUnavailable&&!Forms.SystemInformation.HighContrast&&
                ReadAnimation(0x1042,0,out on,0)&&on!=0; // SPI_GETCLIENTAREAANIMATION
        }
        bool ApplyFade(byte opacity)
        {
            bool ok=true;
            foreach(var z in zones)ok&=z.Win.SetBlend(opacity);
            foreach(var a in looseTiles)ok&=a.Win.SetBlend(opacity);
            fadeLevel=opacity;
            return ok;
        }
        void CancelFade(){if(fadeTimer!=null)fadeTimer.Stop();}
        void ImmediateVisibility()
        {
            CancelFade();
            if(fadeTarget==0)Park(false);
            if(!ApplyFade(255)){
                // Re-upload only on platforms rejecting an alpha-only change.
                foreach(var z in zones){
                    z.Painted=null;
                    if(!parked&&IsTabVisible(z))Paint(z);
                }
                foreach(var a in looseTiles)a.Painted=-1;
                if(!parked)DrawLoose();
            }
        }
        void FadeOutGroups()
        {
            if(parked)return;
            ClearMark();Transition(0);
        }
        void FadeInGroups()
        {
            if(fadeTarget==255&&fadeLevel==255)return;
            Transition(255);
        }
        void Transition(byte target)
        {
            if(fadeTimer!=null&&fadeTimer.Enabled&&target==fadeTarget){
                if(!ApplyFade(fadeLevel)){blendUnavailable=true;ImmediateVisibility();}
                return;
            }
            fadeTarget=target;
            if(fadeLevel==target||!CanFade()){ImmediateVisibility();return;}
            // Set initial opacity before Put() makes any new panels visible.
            if(!ApplyFade(fadeLevel)){blendUnavailable=true;ImmediateVisibility();return;}
            if(fadeTimer==null){
                fadeTimer=Timer(12);
                fadeTimer.Tick+=delegate{StepFade();};
            }
            fadeStamp=Stopwatch.GetTimestamp();
            fadeStart=fadeLevel;
            fadeDuration=Math.Max(24,88d*Math.Abs(target-fadeStart)/255d);
            fadeTimer.Start();
        }
        void StepFade()
        {
            if(ended||!enabled||parked){CancelFade();return;}
            double elapsed=(Stopwatch.GetTimestamp()-fadeStamp)*1000d/Stopwatch.Frequency;
            double t=Math.Min(1,elapsed/fadeDuration);
            double eased=t*(2-t);
            byte level=(byte)Math.Round(fadeStart+(fadeTarget-fadeStart)*eased);
            if(!ApplyFade(level)){blendUnavailable=true;ImmediateVisibility();return;}
            if(level!=fadeTarget)return;
            CancelFade();
            if(level==0)Park(false);
        }
        void DisposeVisibility()
        {
            StopVisibilityEvents();
            if(fadeTimer!=null){fadeTimer.Dispose();fadeTimer=null;}
        }
    }
}
