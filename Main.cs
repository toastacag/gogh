using MelonLoader;
using AvatarPoseEditor.Editor;

[assembly: MelonInfo(typeof(AvatarPoseEditor.Main), "AvatarPoseEditor", "1.0.0", "tototoasta, kasa")]
[assembly: MelonGame("gogh Japan", "gogh")]

namespace AvatarPoseEditor
{
    public class Main : MelonMod
    {
        private readonly PoseEditor _editor = new PoseEditor();

        public override void OnInitializeMelon()
        {
            Log.Msg("[AvatarPoseEditor] 已加载。点击左侧菜单「姿态mod」打开面板。");
        }

        public override void OnUpdate()
        {
            _editor.Update();
        }

        public override void OnLateUpdate()
        {
            _editor.LateUpdate();
        }
    }
}
