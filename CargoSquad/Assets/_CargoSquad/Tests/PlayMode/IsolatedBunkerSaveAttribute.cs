#if UNITY_EDITOR
using System;
using System.IO;
using CargoSquad.Bunker;
using NUnit.Framework;
using NUnit.Framework.Interfaces;
using UnityEngine;

[assembly: CargoSquad.Tests.IsolatedBunkerSave]

namespace CargoSquad.Tests
{
    /// <summary>Legacy cases must not inherit a dead survivor or inventory from an earlier fixture.</summary>
    [AttributeUsage(AttributeTargets.Assembly)]
    public sealed class IsolatedBunkerSaveAttribute : Attribute, ITestAction
    {
        string previous;
        public ActionTargets Targets => ActionTargets.Test;
        public void BeforeTest(ITest test)
        {
            previous = BunkerRepository.FilePathOverride;
            BunkerRepository.FilePathOverride = Path.Combine(Application.temporaryCachePath,
                "Phase3-case-" + Guid.NewGuid().ToString("N") + ".json");
        }
        public void AfterTest(ITest test) => BunkerRepository.FilePathOverride = previous;
    }
}
#endif
