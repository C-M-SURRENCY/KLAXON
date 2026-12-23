namespace Klaxon.Core
{
    /// <summary>
    /// Zero-dependency contract implemented by closed steel doors / bulkheads so
    /// Klaxon.Voice can apply physically distinct occlusion without circular asmdef refs.
    /// </summary>
    public interface IVoiceOccluder
    {
        bool IsOccluding { get; }
        float OcclusionCutoffHz { get; }
        float OcclusionVolumeMult { get; }
    }
}
