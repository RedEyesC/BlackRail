namespace GameLogic
{
    internal abstract class ObjComponent
    {
        protected Obj Owner { get; private set; }

        internal void Init(Obj owner)
        {
            Owner = owner;
            OnInitialize();
        }

        protected virtual void OnInitialize() { }
        public virtual void BeforeUpdate() { }
        public virtual void Update(float nowTime, float elapseSeconds) { }
        public virtual void Dispose() { }
    }
}
