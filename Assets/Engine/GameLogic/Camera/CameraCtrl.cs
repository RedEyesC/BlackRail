using GameFramework.Asset;
using GameFramework.UI;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace GameLogic
{
    internal class CameraCtrl : BaseModule
    {
        private static GameObject _objLayer = null;
        private static Transform _objLayerTrans = null;
        private static Camera _camera = null;
        public static Vector2 resolutionSize = new Vector2(1280.0f, 720.0f);

        private static CameraFollowComponent activeFollow;

        private static Transform _appRoot;

        public override void Init()
        {
            _appRoot = GameObject.Find("_AppRoot").transform;

            //创建场景相机
            GameObject camObj = new GameObject("MainCamera");
            _camera = CreateSceneCamera(camObj);
            camObj.SetParent(_appRoot, false);

            _objLayer = new GameObject("ObjLayer");
            _objLayerTrans = _objLayer.transform;
            _objLayerTrans.position = Vector3.zero;
            _objLayer.SetParent(_appRoot, false);

            //连接上ui相机
            Camera uiCamera = UIManager.GetCamera();
            _camera.GetUniversalAdditionalCameraData().cameraStack.Add(uiCamera);
        }

        public override void Update(float nowTime, float elapseSeconds)
        {
            if (_camera != null)
            {
                activeFollow?.UpdateCamera(_camera);
            }
        }

        private Camera CreateSceneCamera(GameObject obj)
        {
            Camera cam = obj.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.Color;
            cam.cullingMask = 1 << LayerMask.NameToLayer("Default");
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 400.0f;
            cam.fieldOfView = GetFieldOfViewScale();
            cam.orthographic = false;
            cam.depth = 100;
            cam.allowHDR = false;
            cam.allowMSAA = false;
            cam.useOcclusionCulling = false;
            cam.backgroundColor = Color.black;

            return cam;
        }

        private static float GetFieldOfViewScale()
        {
            float screenWidth = Screen.width;
            float screenHeight = Screen.height;

            float scaleX = screenWidth / resolutionSize.x;
            float scaleY = screenHeight / resolutionSize.y;

            float scale = Mathf.Max(scaleX, scaleY);

            return (resolutionSize.y * scale) / screenWidth;
        }

        public static void AddToObjRoot(Transform t)
        {
            t.SetParent(_objLayerTrans, false);
        }

        public static void DestroyLayout(GameObject go)
        {
            UnityEngine.GameObject.Destroy(go);
        }

        public static void SetFollow(CameraFollowComponent follow, float fieldOfView)
        {
            activeFollow = follow;
            SetSceneCameraFov(fieldOfView);
        }

        public static void ClearFollow(CameraFollowComponent follow)
        {
            if (ReferenceEquals(activeFollow, follow))
            {
                activeFollow = null;
            }
        }

        public static void SetSceneCameraFov(float fov)
        {
            if (_camera)
            {
                _camera.fieldOfView = fov * GetFieldOfViewScale();
            }
        }

        public static Camera GetMainCamera()
        {
            return _camera;
        }

        public static float3 GetMainCameraForward()
        {
            return _camera.transform.forward;
        }

        public static void UnLoadAssetAsync(int mapId)
        {
            //TODO
        }
    }
}
