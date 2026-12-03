using System;
using System.Collections.Generic;
using System.Runtime.ExceptionServices;

namespace GameLogic
{
    internal class Obj
    {
        private readonly List<ObjComponent> components = new List<ObjComponent>();
        private bool destroyed;

        public Obj()
        {
            Init();
            // Components can look up their dependencies during initialization.
            foreach (ObjComponent component in components)
            {
                component.Init(this);
            }
        }

        // Register components here before their initialization callbacks run.
        protected virtual void Init() { }

        protected void AddComponent(ObjComponent component)
        {
            if (destroyed)
            {
                throw new ObjectDisposedException(GetType().Name);
            }

            components.Add(component);
        }

        public T GetComponent<T>() where T : ObjComponent
        {
            if (destroyed)
            {
                return null;
            }

            foreach (ObjComponent component in components)
            {
                if (component is T match)
                {
                    return match;
                }
            }

            return null;
        }

        public void Update(float nowTime, float elapseSeconds)
        {
            for (int i = 0; i < components.Count && !destroyed; i++)
            {
                components[i].BeforeUpdate();
            }

            for (int i = 0; i < components.Count && !destroyed; i++)
            {
                components[i].Update(nowTime, elapseSeconds);
            }
        }

        public void Destroy()
        {
            if (destroyed)
            {
                return;
            }

            destroyed = true;
            Exception firstError = null;
            foreach (ObjComponent component in components)
            {
                try
                {
                    component.Dispose();
                }
                catch (Exception exception)
                {
                    firstError ??= exception;
                }
            }

            if (firstError != null)
            {
                ExceptionDispatchInfo.Capture(firstError).Throw();
            }
        }
    }
}
