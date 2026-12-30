using System.Collections.Generic;

namespace AvatarPoseEditor.MMDLoader
{
    public sealed class BoneDeadZoneConfig
    {
    	public float? DeadZoneDeg { get; set; }

    	public float? DeadZoneEndDeg { get; set; }

    	public float? Gain { get; set; }

    	public float? MaxAngleDeg { get; set; }
    }

    public sealed class JointAxisLimitConfig
    {
    	public float X { get; set; } = 180f;

    	public float Y { get; set; } = 180f;

    	public float Z { get; set; } = 180f;
    }

    public sealed class RetargetConfig
    {
    	public bool UseAutoScale { get; set; } = true;

    	public float Scale { get; set; } = 0.0725f;

    	public float ArmIkWeight { get; set; }

    	public float LegIkWeight { get; set; }

    	public float DeadZoneDeg { get; set; } = 2.5f;

    	public float DeadZoneEndDeg { get; set; } = 5f;

    	public float AngleGain { get; set; } = 1f;

    	public float MaxAngleDeg { get; set; } = 150f;

    	public bool DeadZoneEnabled { get; set; }

    	/// <summary>上肢/手指角度比例 + 最大角度限幅（无最小死区）。</summary>
    	public bool LimbLimitEnabled { get; set; } = true;

    	public float ArmRatio { get; set; } = 0.75f;

    	public float ArmMaxAngleDeg { get; set; } = 90f;

    	public float ForearmRatio { get; set; } = 0.85f;

    	public float ForearmMaxAngleDeg { get; set; } = 110f;

    	public float HandRatio { get; set; } = 0.85f;

    	public float HandMaxAngleDeg { get; set; } = 70f;

    	public float FingerRatio { get; set; } = 1f;

    	public float FingerMaxAngleDeg { get; set; } = 90f;

    	/// <summary>手指关节弯曲限制（只保留以指节弯曲轴为主的旋转，钳制弯曲角）。</summary>
    	public bool FingerJointLimitEnabled { get; set; } = true;

    	public float FingerMinDeg { get; set; } = -5f;

    	public float FingerProximalMaxDeg { get; set; } = 90f;

    	public float FingerIntermediateMaxDeg { get; set; } = 105f;

    	public float FingerDistalMaxDeg { get; set; } = 80f;

    	public float ThumbProximalMaxDeg { get; set; } = 60f;

    	public float ThumbIntermediateMaxDeg { get; set; } = 70f;

    	public float ThumbDistalMaxDeg { get; set; } = 80f;

    	/// <summary>歌曲相对动作的偏移（秒）：正数表示音乐延后开始，负数表示跳过开头让音乐提前。</summary>
    	public float MusicOffset { get; set; }

    	/// <summary>实验开关：所有骨骼纯位置映射，启用时跳过所有骨骼后处理（限幅/地板/惯性/避让）。</summary>
    	public bool AllBonePositionMapEnabled { get; set; } = true;


    	/// <summary>实验分支：按虚拟 MMD 骨骼关节位置 → Gogh 静止位置的比例做位置映射，再用 IK 驱动四肢。</summary>
    	public bool PositionMapEnabled { get; set; } = true;

    	public float PositionMapArmWeight { get; set; } = 1f;

    	public float PositionMapLegWeight { get; set; } = 1f;

    	/// <summary>位置映射各轴比例（相对自动/手动基础比例），可单独压缩某方向的位移。</summary>
    	public float PositionMapArmScaleX { get; set; } = 1f;

    	public float PositionMapArmScaleY { get; set; } = 1f;

    	public float PositionMapArmScaleZ { get; set; } = 1f;

    	public float PositionMapLegScaleX { get; set; } = 1f;

    	public float PositionMapLegScaleY { get; set; } = 1f;

    	public float PositionMapLegScaleZ { get; set; } = 1f;

    	/// <summary>程序化惯性：弹簧-阻尼跟随躯干/手臂/手指旋转和骨盆位移。</summary>
    	public bool InertiaEnabled { get; set; } = true;

    	public float InertiaStiffness { get; set; } = 110f;

    	public float InertiaDamping { get; set; } = 16f;

    	public float InertiaAmount { get; set; } = 0.6f;

    	/// <summary>手臂避让：A 朝头方向软压缩 + B 头/躯干胶囊残余避让。</summary>
    	public bool ArmAvoidEnabled { get; set; } = true;

    	public float ArmAvoidSoftAngleDeg { get; set; } = 60f;

    	public float ArmAvoidMinAngleDeg { get; set; } = 25f;

    	public float ArmAvoidHeadOffset { get; set; } = 0.09f;

    	public float ArmAvoidHeadRadius { get; set; } = 0.11f;

    	public float ArmAvoidTorsoRadius { get; set; } = 0.07f;

    	public float ArmAvoidArmRadius { get; set; } = 0.02f;

    	public float ArmAvoidDepthScale { get; set; } = 0.03f;

    	public float ArmAvoidLegRadius { get; set; } = 0.04f;

    	/// <summary>脚部地板约束：按角色脚下支撑平面防止穿地。</summary>
    	public bool FloorCollisionEnabled { get; set; } = true;

    	/// <summary>支撑平面沿法线的额外余量（正数把地板抬高）。</summary>
    	public float FloorOffset { get; set; }

    	/// <summary>重心（センター）Y 位移衰减系数：0=保持原始上下运动，1=完全去掉センター的垂直位移。</summary>
    	public float CenterYDamping { get; set; }

    	/// <summary>高跟鞋适配：脚尖穿地时允许抬高的脚踝高度（米），0=禁用（按平底脚处理）。</summary>
    	public float HeelHeight { get; set; }

    	/// <summary>Hips 腿长反馈：允许的最小膝盖内角（度）。Hips 想低于腿能达到的高度时会被抬回，防止脚目标过近/穿地。</summary>
    	public float HipsLegMinKneeDeg { get; set; } = 25f;

    	/// <summary>镜头 VMD 的位置缩放（MMD 单位 → gogh 世界米）。</summary>
    	public float CameraScale { get; set; } = 0.065f;

    	/// <summary>镜头中心绑定到角色：忽略相机 VMD 的注视中心轨迹，改用角色躯干中心作为注视点。</summary>
    	public bool CameraBindCenter { get; set; } = true;

    	/// <summary>镜头相对角色根节点的额外偏移（米，角色根局部空间）。</summary>
    	public float CameraOffsetX { get; set; }

    	public float CameraOffsetY { get; set; }

    	public float CameraOffsetZ { get; set; }

    	/// <summary>旧版单轴总角度配置（保留兼容）。</summary>
    	public Dictionary<string, float> JointMaxAngles { get; set; }

    	/// <summary>每个关节 X/Y/Z 分别的最大局部旋转角（相对静止姿态，单位度）。</summary>
    	public Dictionary<string, JointAxisLimitConfig> JointAxisLimits { get; set; }

    	public Dictionary<string, BoneDeadZoneConfig> BoneOverrides { get; set; }
    }
}
