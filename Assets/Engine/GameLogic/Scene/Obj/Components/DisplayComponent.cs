using System;
using System.Collections.Generic;
using GameFramework.Asset;
using GameFramework.Interface;
using UnityEngine;

namespace GameLogic
{
    public enum BodyType
    {
        Role,
        Monster,
    }

    internal enum AnimationResourceStatus
    {
        Invalid,
        NotRequested,
        Loading,
        Ready,
        Failed,
    }

    internal enum AnimationPlayResult
    {
        Invalid,
        NotRequested,
        NotReady,
        Failed,
        Played,
    }

    internal sealed class DisplayComponent : ObjComponent
    {
        private readonly BodyType _bodyType;
        private GameObject _rootObj;
        private int _modelID;

        private readonly Dictionary<string, AssetRequest> _reqAnimDict = new Dictionary<string, AssetRequest>();
        private AssetRequest _req;
        private GameObject _obj;

        private AnimPlayableComponent _animationPlayer;

        public Transform Root => _rootObj != null ? _rootObj.transform : null;
        public bool IsModelLoaded => _obj != null;
        public event Action ModelChanged;

        public DisplayComponent(BodyType bodyType)
        {
            _bodyType = bodyType;
        }

        protected override void OnInitialize()
        {
            _rootObj = new GameObject();
            CameraCtrl.AddToObjRoot(_rootObj.transform);
        }

        public override void BeforeUpdate()
        {
            if (_rootObj != null && TryFinishLoading(_rootObj.transform))
            {
                ModelChanged?.Invoke();
            }
        }

        private bool TryFinishLoading(Transform parent)
        {
            AssetRequest request = _req;
            if (request == null || !request.isDone || _obj != null)
            {
                return false;
            }

            if (request.result != Request.Result.Success || !(request.asset is GameObject prefab) || prefab == null)
            {
                ReleaseModel();
                Debug.LogError($"Unable to load model '{request.bundleName}/{request.assetName}': {request.error}");
                return false;
            }

            GameObject instance = GameObject.Instantiate(prefab);
            if (!ReferenceEquals(_req, request))
            {
                CameraCtrl.DestroyLayout(instance);
                return false;
            }

            _obj = instance;
            parent.AddChild(_obj.transform);
            return ReferenceEquals(_req, request) && _obj != null;
        }

        public void SetModelID(int id)
        {
            if (_rootObj == null || (_modelID == id && (_req != null || id == 0)))
            {
                return;
            }

            ReleaseModel();
            _modelID = id;
            _req = AssetManager.LoadAssetAsync(GetModelPath(), id.ToString());
            ModelChanged?.Invoke();
        }

        public override void Dispose()
        {
            GameObject root = _rootObj;
            _rootObj = null;
            ModelChanged = null;
            ReleaseModel();
            if (root != null)
            {
                CameraCtrl.DestroyLayout(root);
            }
        }

        private void ReleaseModel()
        {
            ReleaseAnimationRequests();
            if (_req != null)
            {
                AssetManager.UnLoadAssetAsync(_req);
                _req = null;
            }

            if (_obj != null)
            {
                CameraCtrl.DestroyLayout(_obj);
                _obj = null;
            }

            _animationPlayer = null;
        }

        public AnimationResourceStatus RequestAnimation(string clipName)
        {
            if (_req == null || string.IsNullOrEmpty(clipName))
            {
                return AnimationResourceStatus.Invalid;
            }

            if (_reqAnimDict.TryGetValue(clipName, out AssetRequest request))
            {
                return GetAnimationResourceStatus(request);
            }

            string clipPath = _bodyType == BodyType.Role ? "Anim/0" : GetModelPath();
            request = AssetManager.LoadAssetAsync(clipPath, clipName);
            _reqAnimDict[clipName] = request;
            return GetAnimationResourceStatus(request);
        }

        public AnimationResourceStatus RequestAnimation(AnimPlayableComponent.LinearMixerTransition transition)
        {
            if (_req == null || !CanPlayLinearMixerTransition(transition))
            {
                return AnimationResourceStatus.Invalid;
            }

            AnimationResourceStatus result = AnimationResourceStatus.Ready;
            AnimPlayableComponent.LinearMixerChild[] children = transition.Children;
            for (int i = 0; i < children.Length; i++)
            {
                if (children[i].clip != null)
                {
                    continue;
                }

                AnimationResourceStatus childStatus = RequestAnimation(children[i].name);
                if (childStatus == AnimationResourceStatus.Invalid || childStatus == AnimationResourceStatus.Failed)
                {
                    result = childStatus;
                }
                else if (childStatus == AnimationResourceStatus.Loading && result == AnimationResourceStatus.Ready)
                {
                    result = AnimationResourceStatus.Loading;
                }
            }

            return result;
        }

        public AnimationPlayResult TryPlayAnimation(string clipName, out AnimPlayableComponent.State state)
        {
            return TryPlayAnimation(clipName, 0f, out state);
        }

        public AnimPlayableComponent.State PlayActionAnimation(AnimationClip clip, float fadeDuration)
        {
            return GetAnimationPlayer()?.Play(0, clip, fadeDuration);
        }

        public AnimationPlayResult TryPlayAnimation(string clipName, float fadeDuration, out AnimPlayableComponent.State state)
        {
            state = null;
            AnimationResourceStatus status = TryGetLoadedAnimationClip(clipName, out AnimationClip clip);
            if (status != AnimationResourceStatus.Ready)
            {
                return GetAnimationPlayResult(status);
            }

            AnimPlayableComponent animationPlayer = GetAnimationPlayer();
            state = animationPlayer != null ? animationPlayer.Play(clip, fadeDuration, true) : null;
            return state != null ? AnimationPlayResult.Played : AnimationPlayResult.NotReady;
        }

        public AnimationPlayResult TryPlayAnimation(
            AnimPlayableComponent.LinearMixerTransition transition,
            out AnimPlayableComponent.State state
        )
        {
            state = null;
            if (!CanPlayLinearMixerTransition(transition))
            {
                return AnimationPlayResult.Invalid;
            }

            AnimPlayableComponent.LinearMixerTransition resolvedTransition = CopyLinearMixerTransition(transition);
            AnimPlayableComponent.LinearMixerChild[] children = resolvedTransition.Children;
            for (int i = 0; i < children.Length; i++)
            {
                AnimPlayableComponent.LinearMixerChild child = children[i];
                if (child.clip != null)
                {
                    continue;
                }

                AnimationResourceStatus childStatus = TryGetLoadedAnimationClip(child.name, out AnimationClip clip);
                if (childStatus != AnimationResourceStatus.Ready)
                {
                    return GetAnimationPlayResult(childStatus);
                }

                child.clip = clip;
                children[i] = child;
            }

            AnimPlayableComponent animationPlayer = GetAnimationPlayer();
            if (animationPlayer == null)
            {
                return AnimationPlayResult.NotReady;
            }

            state = animationPlayer.Play(resolvedTransition);
            return state != null ? AnimationPlayResult.Played : AnimationPlayResult.Failed;
        }

        private bool CanPlayLinearMixerTransition(AnimPlayableComponent.LinearMixerTransition transition)
        {
            if (transition == null)
            {
                return false;
            }

            AnimPlayableComponent.LinearMixerChild[] children = transition.Children;
            if (children == null || children.Length == 0)
            {
                return false;
            }

            for (int i = 0; i < children.Length; i++)
            {
                if (children[i].clip == null && string.IsNullOrEmpty(children[i].name))
                {
                    return false;
                }
            }

            return true;
        }

        private AnimationResourceStatus TryGetLoadedAnimationClip(string clipName, out AnimationClip clip)
        {
            clip = null;
            if (string.IsNullOrEmpty(clipName))
            {
                return AnimationResourceStatus.Invalid;
            }

            if (!_reqAnimDict.TryGetValue(clipName, out AssetRequest request))
            {
                return AnimationResourceStatus.NotRequested;
            }

            AnimationResourceStatus status = GetAnimationResourceStatus(request);
            if (status != AnimationResourceStatus.Ready)
            {
                return status;
            }

            clip = GetLoadedAnimationClip(request);
            return clip != null ? AnimationResourceStatus.Ready : AnimationResourceStatus.Failed;
        }

        private static AnimationPlayResult GetAnimationPlayResult(AnimationResourceStatus status)
        {
            switch (status)
            {
                case AnimationResourceStatus.NotRequested:
                    return AnimationPlayResult.NotRequested;
                case AnimationResourceStatus.Loading:
                    return AnimationPlayResult.NotReady;
                case AnimationResourceStatus.Failed:
                    return AnimationPlayResult.Failed;
                default:
                    return AnimationPlayResult.Invalid;
            }
        }

        private static AnimationResourceStatus GetAnimationResourceStatus(AssetRequest request)
        {
            if (request == null)
            {
                return AnimationResourceStatus.Invalid;
            }

            if (!request.isDone)
            {
                return AnimationResourceStatus.Loading;
            }

            return request.result == Request.Result.Success
                ? AnimationResourceStatus.Ready
                : AnimationResourceStatus.Failed;
        }

        private static AnimationClip GetLoadedAnimationClip(AssetRequest request)
        {
            return request?.asset as AnimationClip;
        }

        private AnimPlayableComponent GetAnimationPlayer()
        {
            if (_obj == null)
            {
                return null;
            }

            if (_animationPlayer == null)
            {
                _animationPlayer = _obj.AddComponent<AnimPlayableComponent>();
            }

            if (!_animationPlayer.IsGraphInitialized)
            {
                _animationPlayer.Initialize();
            }

            return _animationPlayer;
        }

        public override void Update(float nowTime, float elapseSeconds)
        {
            if (_obj == null || elapseSeconds <= 0f)
            {
                return;
            }

            if (_animationPlayer)
            {
                _animationPlayer.UpdateGraph(elapseSeconds);
            }
        }

        private static AnimPlayableComponent.LinearMixerChild[] CopyLinearMixerChildren(AnimPlayableComponent.LinearMixerChild[] source)
        {
            AnimPlayableComponent.LinearMixerChild[] result = new AnimPlayableComponent.LinearMixerChild[source.Length];
            Array.Copy(source, result, source.Length);
            return result;
        }

        private static AnimPlayableComponent.LinearMixerTransition CopyLinearMixerTransition(
            AnimPlayableComponent.LinearMixerTransition source
        )
        {
            return new AnimPlayableComponent.LinearMixerTransition(
                CopyLinearMixerChildren(source.Children),
                source.DefaultParameter,
                source.ExtrapolateSpeed,
                source.Key
            )
            {
                FadeDuration = source.FadeDuration,
                Restart = source.Restart,
                WarpStride = source.WarpStride,
            };
        }

        private void ReleaseAnimationRequests()
        {
            foreach (AssetRequest request in _reqAnimDict.Values)
            {
                if (request != null)
                {
                    AssetManager.UnLoadAssetAsync(request);
                }
            }

            _reqAnimDict.Clear();
        }

        private string GetModelPath()
        {
            return _bodyType switch
            {
                BodyType.Role => $"Model/Role/{_modelID}",
                BodyType.Monster => $"Model/Monster/{_modelID}",
                _ => string.Empty,
            };
        }
    }
}
