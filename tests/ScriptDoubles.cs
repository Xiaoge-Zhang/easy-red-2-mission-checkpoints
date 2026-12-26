using System.Collections.Generic;
using MoonSharp.Interpreter;
using UnityEngine;

namespace MoonSharp.Interpreter
{
    public enum DataType { Number, Boolean }
    public class DynValue
    {
        public DataType Type;
        public double Number;
        public bool Boolean;
        public static DynValue NewNumber(double n) => new() { Type = DataType.Number, Number = n };
        public static DynValue NewBoolean(bool b) => new() { Type = DataType.Boolean, Boolean = b };
    }
}

public static class Lua_Globals
{
    public static readonly Dictionary<string, DynValue> Values = new();
    public static bool has(string name) => Values.ContainsKey(name);
    public static DynValue get(string name) => Values[name];
    public static void set(DynValue value, string name) => Values[name] = value;
}

public static class Lua_API
{
    public static int Dead;
    public static readonly List<Vector3> BridgeCalls = new();
    public static void destroyAll(Vector3 pos, float radius, bool damage)
    {
        if (damage || radius != 15f) throw new System.Exception("Unexpected bridge parameters");
        BridgeCalls.Add(pos);
    }
    public static void achievement(string name, float delay) { }
    public static int countDeceasedDefenders() => Dead;
    public static int getTimeOfDayHour() => 15;
    public static int getTimeOfDayMinute() => 31;
}
