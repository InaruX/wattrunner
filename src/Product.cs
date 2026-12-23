using System;
using System.Reflection;

namespace Wattrunner
{
    /// <summary>Nombre y versión. Todo lo que Windows ve con nombre propio (tarea, carpetas, sesiones, plan de energía) sale de aquí.</summary>
    internal static class Product
    {
        public const string Name = "Wattrunner", Id = "Wattrunner";
        /// <summary>La escribe compilar.ps1 a partir del archivo VERSION.</summary>
        public static readonly string Version = ((AssemblyInformationalVersionAttribute)Attribute.GetCustomAttribute(typeof(Product).Assembly, typeof(AssemblyInformationalVersionAttribute)))?.InformationalVersion ?? "?";
    }
}
