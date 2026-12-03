using UnityEngine;

namespace GameLogic
{
    internal class Monster : Obj
    {
        private int _monsterId;

        public float cd = 0.1f;
        public int attackRange = 9;

        public Vector2 _tempVector = new Vector2();

        public int monsterId
        {
            get { return _monsterId; }
        }

        protected override void Init()
        {
            AddComponent(new DisplayComponent(BodyType.Monster));
        }

        public void InitModel(int monsterId) { }
    }
}
