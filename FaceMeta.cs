namespace AvatarPoseEditor
{
    /// <summary>游戏表情 blendshape 的分类与是否可叠加。</summary>
    public struct FaceMeta
    {
        public int Group;
        public bool IsNotExclusive;

        public FaceMeta(int group, bool isNotExclusive)
        {
            Group = group;
            IsNotExclusive = isNotExclusive;
        }
    }
}
