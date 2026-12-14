using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace HbUiKit
{
    /// <summary>
    /// 게임에 들어 있는 glTFast 로 StreamingAssets/Models 의 glb 를 읽어 주는 작은 도우미입니다.
    /// HbTravelScene 이 행성과 탐사선 모델을 읽을 때 씁니다.
    ///
    ///   HbGltfLoader.Install();   // 게임 시작 때 한 번. glTFast 가 없으면 false 를 돌려주고 아무 일도 하지 않습니다.
    ///
    /// glTFast 를 이름으로 찾아 부르기 때문에(리플렉션), 프로젝트에 glTFast 가 없어도 컴파일 오류가 나지 않습니다.
    /// 원본에 모델을 읽는 함수가 이미 있다면 이 파일 대신 HbTravelScene.ModelLoader 에 그 함수를 직접 연결해도 됩니다.
    /// </summary>
    public static class HbGltfLoader
    {
        /// <summary>모델 폴더(StreamingAssets 기준)와 확장자.</summary>
        public static string Folder = "Models";
        public static string Extension = ".glb";

        class Job
        {
            public object import;
            public Task<bool> task;
            public Transform parent;
            public Action<bool> done;
        }

        static readonly List<Job> jobs = new List<Job>();
        static readonly List<object> imports = new List<object>();
        static Type importType;
        static MethodInfo loadFile, instantiate;
        static bool searched, registered;

        /// <summary>glTFast 를 쓸 수 있는가.</summary>
        public static bool IsAvailable
        {
            get
            {
                if (!searched)
                {
                    searched = true;
                    try
                    {
                        importType = Type.GetType("GLTFast.GltfImport, glTFast");
                        if (importType != null)
                        {
                            foreach (MethodInfo m in importType.GetMethods())
                            {
                                ParameterInfo[] ps = m.GetParameters();
                                if (m.Name == "LoadFile" && ps.Length == 4 && ps[0].ParameterType == typeof(string)) loadFile = m;
                                if (m.Name == "InstantiateMainScene" && ps.Length == 1 && ps[0].ParameterType == typeof(Transform)) instantiate = m;
                            }
                        }
                    }
                    catch (Exception) { importType = null; }
                }
                return importType != null && loadFile != null && instantiate != null;
            }
        }

        /// <summary>HbTravelScene 의 모델 읽기에 연결합니다. glTFast 가 없으면 false.</summary>
        public static bool Install()
        {
            if (!IsAvailable) return false;
            HbTravelScene.ModelLoader = Load;
            HbTravelScene.ReleaseModels = ReleaseAll;
            return true;
        }

        /// <summary>modelName(확장자 없음)을 읽어 parent 아래에 만듭니다. 파일이 없거나 glTFast 가 없으면 false 를 돌려주고 done 은 부르지 않습니다.</summary>
        public static bool Load(string modelName, Transform parent, Action<bool> done)
        {
            if (!IsAvailable || parent == null) return false;
            string path = Path.Combine(Path.Combine(Application.streamingAssetsPath, Folder), modelName + Extension);
            if (!File.Exists(path)) return false;
            try
            {
                object import = Activator.CreateInstance(importType, new object[] { null, null, null, null });
                var task = loadFile.Invoke(import, new object[] { path, null, null, CancellationToken.None }) as Task<bool>;
                if (task == null) return false;
                imports.Add(import);
                jobs.Add(new Job { import = import, task = task, parent = parent, done = done });
                if (!registered) { registered = true; HbRuntime.AddTicker(Tick); }
                return true;
            }
            catch (Exception e)
            {
                Debug.LogWarning("HbGltfLoader: " + modelName + " 을 읽지 못했습니다. " + e.Message);
                return false;
            }
        }

        /// <summary>읽어 둔 모델의 메시와 그림을 메모리에서 풉니다. 만든 오브젝트를 지운 뒤에 부르세요.</summary>
        public static void ReleaseAll()
        {
            jobs.Clear();
            for (int i = 0; i < imports.Count; i++)
            {
                var d = imports[i] as IDisposable;
                try { if (d != null) d.Dispose(); }
                catch (Exception) { }
            }
            imports.Clear();
        }

        static void Tick(float dt)
        {
            for (int i = jobs.Count - 1; i >= 0; i--)
            {
                Job j = jobs[i];
                if (!j.task.IsCompleted) continue;
                jobs.RemoveAt(i);
                bool ok = false;
                try
                {
                    ok = j.task.Status == TaskStatus.RanToCompletion && j.task.Result && j.parent != null
                        && (bool)instantiate.Invoke(j.import, new object[] { j.parent });
                }
                catch (Exception e) { Debug.LogWarning("HbGltfLoader: " + e.Message); }
                if (j.done != null) j.done(ok);
            }
        }

        internal static void ResetStatics()
        {
            jobs.Clear(); imports.Clear();
            importType = null; loadFile = null; instantiate = null;
            searched = false; registered = false;
            Folder = "Models"; Extension = ".glb";
        }
    }
}
