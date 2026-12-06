// Unity 6.5+ ships [NoAutoStaticsCleanup] (statics analyzer UAL0010/UAL0013, Enter Play Mode without domain reload).
// On older Unity 6 versions this no-op stand-in keeps the package compiling.
#if !UNITY_6000_5_OR_NEWER
using System;
using System.Runtime.CompilerServices;

[assembly: InternalsVisibleTo("UnityCoder.CreatureForge.Editor")]

namespace Unity.Scripting.LifecycleManagement
{
    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct | AttributeTargets.Field | AttributeTargets.Property | AttributeTargets.Event)]
    internal sealed class NoAutoStaticsCleanupAttribute : Attribute { }
}
#endif
