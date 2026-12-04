using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

// Gets all of the game's own code ready while the loading screen is up. Without this, every piece of code is turned into
// machine code the first time it is needed, which makes small hitches in the middle of the game.
// (Does nothing in an IL2CPP build: there all code is ready from the start.)
public static class WarmUp
{
    static readonly List<RuntimeMethodHandle> waiting = new List<RuntimeMethodHandle>();
    static bool listed;
    static int at;

    public static bool Done => listed && at >= waiting.Count;
    public static float Seconds { get; private set; }        // time spent so far
    public static int Count => waiting.Count;

    // Works for about this many seconds. True when everything is ready.
    public static bool Step(float seconds)
    {
#if ENABLE_IL2CPP
        listed = true;
#else
        if (Done) return true;
        float began = Time.realtimeSinceStartup;
        if (!listed) List();
        while (at < waiting.Count && Time.realtimeSinceStartup - began < seconds)
        {
            try { waiting[at].GetFunctionPointer(); }
            catch (Exception) { }                            // some methods cannot be prepared: never mind
            at++;
        }
        Seconds += Time.realtimeSinceStartup - began;
#endif
        return Done;
    }

    static void List()
    {
        listed = true;
        const BindingFlags all = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
        Type[] types;
        try { types = typeof(WarmUp).Assembly.GetTypes(); }
        catch (ReflectionTypeLoadException e) { types = e.Types; }
        foreach (var t in types)
        {
            if (t == null || t.ContainsGenericParameters) continue;
            foreach (var m in t.GetMethods(all)) Add(m);
            foreach (var m in t.GetConstructors(all)) if (!m.IsStatic) Add(m);
        }
    }

    static void Add(MethodBase m)
    {
        if (m.IsAbstract || m.ContainsGenericParameters || (m.Attributes & MethodAttributes.PinvokeImpl) != 0 || (m.GetMethodImplementationFlags() & MethodImplAttributes.InternalCall) != 0) return;
        waiting.Add(m.MethodHandle);
    }
}
