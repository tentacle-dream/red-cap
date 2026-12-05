using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Unimator.ConstraintManaher
{
    // Compiled once per binding. Rewrites boxed structs on the way back up (Color.r, Vector3.x, etc).
    sealed class AnimBonePropertyAccessor
    {
        readonly Object _target;
        readonly List<MemberInfo> _members = new List<MemberInfo>();
        readonly List<int> _indices = new List<int>();
        readonly int _blendShape = -1;
        readonly bool _active;
        readonly Type _valueType;
        public bool Discrete => _valueType == typeof(bool) || _valueType.IsEnum || _valueType == typeof(int) || _valueType == typeof(long);

        AnimBonePropertyAccessor(Object target, int blendShape)
        { _target = target; _blendShape = blendShape; _valueType = typeof(float); }
        AnimBonePropertyAccessor(GameObject target)
        { _target = target; _active = true; _valueType = typeof(bool); }
        AnimBonePropertyAccessor(Object target, string path)
        {
            _target = target;
            Type type = target.GetType();
            foreach (string part in path.Replace(".Array.data[", "[").Split('.'))
            {
                int bracket = part.IndexOf('[');
                string name = bracket < 0 ? part : part.Substring(0, bracket);
                MemberInfo member = FindMember(type, name);
                if (member == null) throw new ArgumentException("Unsupported animated property: " + path);
                type = member is FieldInfo field ? field.FieldType : ((PropertyInfo)member).PropertyType;
                int index = bracket < 0 ? -1 : int.Parse(part.Substring(bracket + 1).TrimEnd(']'), CultureInfo.InvariantCulture);
                _members.Add(member); _indices.Add(index);
                if (index >= 0) type = type.IsArray ? type.GetElementType() : type.GetGenericArguments()[0];
            }
            _valueType = type;
            if (!typeof(Object).IsAssignableFrom(type) && type != typeof(float) && type != typeof(double) && type != typeof(int) && type != typeof(long) && type != typeof(bool) && !type.IsEnum)
                throw new ArgumentException("Only numeric and object reference properties are supported");
            Read(); // Validate the current nested containers and array indices before accepting a track.
        }
        public static AnimBonePropertyAccessor Create(Object target, string path)
        {
            if (target == null || string.IsNullOrEmpty(path)) return null;
            try
            {
                if (path == "m_IsActive" && target is GameObject go) return new AnimBonePropertyAccessor(go);
                if (path.StartsWith("blendShape.", StringComparison.Ordinal) && target is SkinnedMeshRenderer renderer)
                {
                    int index = renderer.sharedMesh != null ? renderer.sharedMesh.GetBlendShapeIndex(path.Substring(11)) : -1;
                    return index < 0 ? null : new AnimBonePropertyAccessor(target, index);
                }
                return new AnimBonePropertyAccessor(target, path);
            }
            catch (Exception exception) when (exception is ArgumentException || exception is IndexOutOfRangeException || exception is TargetInvocationException || exception is NullReferenceException || exception is InvalidOperationException)
            { return null; }
        }
        public object Read()
        {
            if (_active) return ((GameObject)_target).activeSelf;
            if (_blendShape >= 0) return ((SkinnedMeshRenderer)_target).GetBlendShapeWeight(_blendShape);
            object value = _target;
            for (int i = 0; i < _members.Count; i++)
            {
                value = Get(_members[i], value);
                if (_indices[i] >= 0) value = ((IList)value)[_indices[i]];
            }
            return value;
        }
        public void Write(object value)
        {
            if (_active) { ((GameObject)_target).SetActive(Convert.ToSingle(value) >= 0.5f); return; }
            if (_blendShape >= 0) { ((SkinnedMeshRenderer)_target).SetBlendShapeWeight(_blendShape, Convert.ToSingle(value)); return; }
            object converted;
            if (typeof(Object).IsAssignableFrom(_valueType)) converted = value;
            else if (_valueType == typeof(bool)) converted = Convert.ToSingle(value) >= 0.5f;
            else if (_valueType.IsEnum) converted = Enum.ToObject(_valueType, Mathf.RoundToInt(Convert.ToSingle(value)));
            else if (_valueType == typeof(int)) converted = Mathf.RoundToInt(Convert.ToSingle(value));
            else if (_valueType == typeof(long)) converted = (long)Math.Round(Convert.ToDouble(value));
            else converted = Convert.ChangeType(value, _valueType, CultureInfo.InvariantCulture);
            WriteNested(_target, 0, converted);
        }
        object WriteNested(object owner, int depth, object value)
        {
            MemberInfo member = _members[depth];
            int index = _indices[depth];
            object child = Get(member, owner);
            if (index >= 0)
            {
                var list = (IList)child;
                list[index] = depth == _members.Count - 1 ? value : WriteNested(list[index], depth + 1, value);
            }
            else child = depth == _members.Count - 1 ? value : WriteNested(child, depth + 1, value);
            // Reference containers do not need assignment; readonly array/list fields remain valid.
            if (depth == _members.Count - 1 && index < 0 || child != null && child.GetType().IsValueType) Set(member, owner, child);
            return owner;
        }
        static object Get(MemberInfo member, object owner) => member is FieldInfo field ? field.GetValue(owner) : ((PropertyInfo)member).GetValue(owner);
        static void Set(MemberInfo member, object owner, object value)
        { if (member is FieldInfo field) field.SetValue(owner, value); else ((PropertyInfo)member).SetValue(owner, value); }
        static MemberInfo FindMember(Type type, string name)
        {
            string alias = name.StartsWith("m_", StringComparison.Ordinal) ? name.Substring(2) : name;
            for (Type current = type; current != null; current = current.BaseType)
            {
                const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
                foreach (var property in current.GetProperties(flags))
                    if (property.GetIndexParameters().Length == 0 && property.CanRead && property.CanWrite &&
                        (property.Name == name || string.Equals(property.Name, alias, StringComparison.OrdinalIgnoreCase))) return property;
                foreach (var field in current.GetFields(flags))
                    if (!field.IsInitOnly && (field.Name == name || string.Equals(field.Name, alias, StringComparison.OrdinalIgnoreCase))) return field;
            }
            return null;
        }
    }
}
