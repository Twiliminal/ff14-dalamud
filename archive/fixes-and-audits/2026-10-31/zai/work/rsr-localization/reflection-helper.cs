using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Reflection;

namespace RotationSolver.Basic.Helpers;

/// <summary>
/// Helper class for reflection-related operations.
/// </summary>
internal static class ReflectionHelper
{
	private static readonly ConcurrentDictionary<(Type type, Type ofT), PropertyInfo[]> s_staticPropsCache = new ConcurrentDictionary<(Type, Type), PropertyInfo[]>();

	private static readonly ConcurrentDictionary<Type, MethodInfo[]> s_methodsCache = new ConcurrentDictionary<Type, MethodInfo[]>();

	/// <summary>
	/// Gets the static properties of a specified type.
	/// </summary>
	/// <typeparam name="T">The type of the properties to get.</typeparam>
	/// <param name="type">The type to get the properties from.</param>
	/// <returns>An array of static properties of the specified type.</returns>
	internal static PropertyInfo[] GetStaticProperties<T>(this Type? type)
	{
		if (type == null)
		{
			return Array.Empty<PropertyInfo>();
		}
		if (s_staticPropsCache.TryGetValue((type, typeof(T)), out PropertyInfo[] value))
		{
			return value;
		}
		PropertyInfo[] properties = type.GetProperties(BindingFlags.Static | BindingFlags.Public);
		List<PropertyInfo> list = new List<PropertyInfo>();
		PropertyInfo[] array = properties;
		foreach (PropertyInfo propertyInfo in array)
		{
			if (typeof(T).IsAssignableFrom(propertyInfo.PropertyType) && propertyInfo.GetCustomAttribute<ObsoleteAttribute>() == null)
			{
				list.Add(propertyInfo);
			}
		}
		Type? baseType = type.BaseType;
		PropertyInfo[] array2 = (((object)baseType != null) ? baseType.GetStaticProperties<T>() : null) ?? Array.Empty<PropertyInfo>();
		PropertyInfo[] array3 = new PropertyInfo[list.Count + array2.Length];
		list.CopyTo(array3, 0);
		if (array2.Length != 0)
		{
			Array.Copy(array2, 0, array3, list.Count, array2.Length);
		}
		s_staticPropsCache[(type, typeof(T))] = array3;
		return array3;
	}

	/// <summary>
	/// Gets all method information from a specified type.
	/// </summary>
	/// <param name="type">The type to get the methods from.</param>
	/// <returns>An enumerable of method information.</returns>
	internal static IEnumerable<MethodInfo> GetAllMethodInfo(this Type? type)
	{
		if (type == null)
		{
			return Array.Empty<MethodInfo>();
		}
		if (s_methodsCache.TryGetValue(type, out MethodInfo[] value))
		{
			return value;
		}
		MethodInfo[] methods = type.GetMethods(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
		List<MethodInfo> list = new List<MethodInfo>();
		MethodInfo[] array = methods;
		foreach (MethodInfo methodInfo in array)
		{
			if (!methodInfo.IsConstructor)
			{
				list.Add(methodInfo);
			}
		}
		IEnumerable<MethodInfo> obj = type.BaseType?.GetAllMethodInfo() ?? Array.Empty<MethodInfo>();
		List<MethodInfo> list2 = new List<MethodInfo>(list.Count + 8);
		list2.AddRange(list);
		foreach (MethodInfo item in obj)
		{
			list2.Add(item);
		}
		MethodInfo[] array2 = list2.ToArray();
		s_methodsCache[type] = array2;
		return array2;
	}

	/// <summary>
	/// Gets the property information for a specified property name.
	/// </summary>
	/// <param name="type">The type to get the property from.</param>
	/// <param name="name">The name of the property.</param>
	/// <returns>The property information if found, otherwise null.</returns>
	internal static PropertyInfo? GetPropertyInfo(this Type type, string name)
	{
		ArgumentNullException.ThrowIfNull(type, "type");
		if (string.IsNullOrEmpty(name))
		{
			throw new ArgumentException("Property name cannot be null or empty", "name");
		}
		PropertyInfo? propertyInfo = type.GetProperty(name, BindingFlags.Static | BindingFlags.Public);
		if ((object)propertyInfo == null)
		{
			Type? baseType = type.BaseType;
			if ((object)baseType == null)
			{
				return null;
			}
			propertyInfo = baseType.GetPropertyInfo(name);
		}
		return propertyInfo;
	}

	/// <summary>
	/// Gets the method information for a specified method name.
	/// </summary>
	/// <param name="type">The type to get the method from.</param>
	/// <param name="name">The name of the method.</param>
	/// <returns>The method information if found, otherwise null.</returns>
	internal static MethodInfo? GetMethodInfo(this Type? type, string name)
	{
		if (type == null)
		{
			return null;
		}
		if (string.IsNullOrEmpty(name))
		{
			throw new ArgumentException("Method name cannot be null or empty", "name");
		}
		MethodInfo? methodInfo = type.GetMethod(name, BindingFlags.Static | BindingFlags.Public);
		if ((object)methodInfo == null)
		{
			Type? baseType = type.BaseType;
			if ((object)baseType == null)
			{
				return null;
			}
			methodInfo = baseType.GetMethodInfo(name);
		}
		return methodInfo;
	}
}
