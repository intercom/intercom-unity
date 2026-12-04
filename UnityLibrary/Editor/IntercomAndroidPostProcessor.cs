#if UNITY_ANDROID
using System.IO;
using System.Xml;
using UnityEditor.Android;
using UnityEngine;

namespace Intercom.Editor
{
    public class IntercomAndroidPostProcessor : IPostGenerateGradleAndroidProject
    {
        private const string AndroidNamespace = "http://schemas.android.com/apk/res/android";
        private const string RegionMetaName = "io.intercom.android.sdk.server.region";

        public int callbackOrder => 100;

        public void OnPostGenerateGradleAndroidProject(string path)
        {
            AppendKeepRules(path);
            ConfigureRegion(path);
        }

        private const string KeepRulesMarker = "# Intercom Unity wrapper keep rules";

        // IntercomPlugin and its androidx calls are reached only by name (C# AndroidJavaClass,
        // Class.forName/getMethod, and Proxy dispatch on interface method names), so R8 renames
        // them when the host app minifies.
        private const string KeepRules = KeepRulesMarker + @"
-keep class com.intercom.unity.IntercomPlugin {
    public static <methods>;
}
-keep class io.intercom.android.sdk.api.HeaderInterceptor {
    public static void setUnityVersion(android.content.Context, java.lang.String);
}
-keep class androidx.lifecycle.ViewTreeLifecycleOwner {
    public static *** get(android.view.View);
    public static void set(android.view.View, androidx.lifecycle.LifecycleOwner);
}
-keep interface androidx.lifecycle.LifecycleOwner {
    *** getLifecycle();
}
-keep class androidx.lifecycle.LifecycleRegistry {
    public <init>(androidx.lifecycle.LifecycleOwner);
    public void handleLifecycleEvent(androidx.lifecycle.Lifecycle$Event);
}
-keep enum androidx.lifecycle.Lifecycle$Event {
    public static **[] values();
}
-keep interface androidx.savedstate.SavedStateRegistryOwner {
    *** getSavedStateRegistry();
}
-keep class androidx.savedstate.SavedStateRegistryController {
    public static *** create(androidx.savedstate.SavedStateRegistryOwner);
    public void performAttach();
    public void performRestore(android.os.Bundle);
    public *** getSavedStateRegistry();
}
-keep class androidx.savedstate.ViewTreeSavedStateRegistryOwner {
    public static void set(android.view.View, androidx.savedstate.SavedStateRegistryOwner);
}
-keep interface androidx.lifecycle.ViewModelStoreOwner {
    *** getViewModelStore();
}
-keep class androidx.lifecycle.ViewModelStore {
    public <init>();
}
-keep class androidx.lifecycle.ViewTreeViewModelStoreOwner {
    public static void set(android.view.View, androidx.lifecycle.ViewModelStoreOwner);
}
";

        // unityLibrary's build.gradle lists proguard-unity.txt in consumerProguardFiles, so the
        // rules reach the launcher's R8 pass without editing any Gradle file.
        private static void AppendKeepRules(string path)
        {
            string proguardPath = Path.Combine(path, "proguard-unity.txt");
            string existing = File.Exists(proguardPath) ? File.ReadAllText(proguardPath) : string.Empty;
            if (existing.Contains(KeepRulesMarker))
            {
                return;
            }

            string separator = existing.Length == 0 || existing.EndsWith("\n") ? string.Empty : "\n";
            File.WriteAllText(proguardPath, existing + separator + KeepRules);
        }

        private static void ConfigureRegion(string path)
        {
            string manifestPath = Path.Combine(path, "src", "main", "AndroidManifest.xml");
            if (!File.Exists(manifestPath))
            {
                Debug.LogWarning($"[Intercom] Could not find AndroidManifest.xml at '{manifestPath}'; data hosting region not configured.");
                return;
            }

            Region region = IntercomRegionResolver.Resolve();
            string regionValue = RegionResourceReference(region);

            var doc = new XmlDocument();
            doc.Load(manifestPath);

            XmlNode application = doc.SelectSingleNode("/manifest/application");
            if (application == null)
            {
                Debug.LogWarning("[Intercom] No <application> element in AndroidManifest.xml; data hosting region not configured.");
                return;
            }

            XmlElement meta = FindRegionMetaData(application);
            if (meta == null)
            {
                meta = doc.CreateElement("meta-data");
                meta.SetAttribute("name", AndroidNamespace, RegionMetaName);
                application.AppendChild(meta);
            }

            // Overwrite so switching regions across rebuilds is clean.
            meta.SetAttribute("value", AndroidNamespace, regionValue);
            doc.Save(manifestPath);

            Debug.Log($"[Intercom] Android build configured for {region} data hosting region ({regionValue}).");
        }

        private static XmlElement FindRegionMetaData(XmlNode application)
        {
            foreach (XmlNode node in application.ChildNodes)
            {
                if (node is XmlElement element &&
                    element.LocalName == "meta-data" &&
                    element.GetAttribute("name", AndroidNamespace) == RegionMetaName)
                {
                    return element;
                }
            }

            return null;
        }

        // Resource reference provided by the Intercom Android SDK; note Android spells Australia "aus".
        private static string RegionResourceReference(Region region)
        {
            switch (region)
            {
                case Region.EU:
                    return "@integer/intercom_server_region_eu";
                case Region.AU:
                    return "@integer/intercom_server_region_aus";
                default:
                    return "@integer/intercom_server_region_us";
            }
        }
    }
}
#endif
