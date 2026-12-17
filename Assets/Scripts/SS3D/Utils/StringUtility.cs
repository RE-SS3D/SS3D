using System;
using System.Text.RegularExpressions;
using UnityEngine;

namespace SS3D.Utils
{
    public static class StringUtility
    {
        public static string Colorize(this string text, string color)
        {
            return $"<color={color}>{text}</color>";
        }

        /// <summary>
        /// A PascalCase name as words: "AtmosPipesSupply" → "Atmos Pipes Supply", "IDCard" → "ID Card". Acronyms and
        /// trailing digits stay whole ("APC", "AtmosFilterL2").
        /// </summary>
        public static string SpaceWords(this string name) =>
            string.IsNullOrEmpty(name)
                ? name
                : Regex.Replace(name, "(?<=[a-z])(?=[A-Z])|(?<=[A-Z])(?=[A-Z][a-z])", " ");

        /// <summary>
        /// Extension method to return an enum value of type T for the given string.
        /// </summary>
        /// <typeparam name="T"></typeparam>
        /// <param name="value"></param>
        /// <returns></returns>
        public static T ToEnum<T>(this string value)
        {
            return (T)Enum.Parse(typeof(T), value, true);
        }
    }
}