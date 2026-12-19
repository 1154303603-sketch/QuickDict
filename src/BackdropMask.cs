using System;
using System.Runtime.InteropServices;
using Windows.Graphics.Effects;
using Windows.UI.Composition;

namespace QuickDict {
    // Describe the built-in Direct2D AlphaMask node to Windows Composition.
    [ComVisible(true),Guid("2FC57384-A068-44D7-A331-30982FCF7177")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IGraphicsEffectD2D1Interop {
        void GetEffectId(out Guid id);
        void GetNamedPropertyMapping([MarshalAs(UnmanagedType.LPWStr)]string name,out uint index,out uint mapping);
        void GetPropertyCount(out uint count);
        void GetProperty(uint index,out IntPtr value);
        void GetSource(uint index,out IntPtr source);
        void GetSourceCount(out uint count);
    }

    [ComVisible(true),ClassInterface(ClassInterfaceType.None)]
    public sealed class BackdropMask : IGraphicsEffect,IGraphicsEffectSource,IGraphicsEffectD2D1Interop {
        readonly CompositionEffectSourceParameter[] inputs={
            new CompositionEffectSourceParameter("scene"),new CompositionEffectSourceParameter("mask")
        };
        public string Name {get;set;}
        public void GetEffectId(out Guid id) {id=new Guid("C80ECFF0-3FD5-4F05-8328-C5D1724B4F0A");}
        public void GetNamedPropertyMapping(string name,out uint index,out uint mapping) {throw new ArgumentException();}
        public void GetPropertyCount(out uint count) {count=0;}
        public void GetProperty(uint index,out IntPtr value) {throw new ArgumentOutOfRangeException();}
        public void GetSource(uint index,out IntPtr source) {
            source=Marshal.GetComInterfaceForObject(inputs[index],typeof(IGraphicsEffectSource));
        }
        public void GetSourceCount(out uint count) {count=2;}
    }
}
