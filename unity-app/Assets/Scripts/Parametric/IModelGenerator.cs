using UnityEngine;

namespace ParametricVR.Parametric
{
    /// <summary>
    /// A generator turns a ParameterSet into a mesh. Local generators run
    /// instantly on-device; the remote generator round-trips to the backend
    /// CAD kernel for shapes that need real B-rep operations.
    /// </summary>
    public interface IModelGenerator
    {
        string TemplateId { get; }
        ParameterSet CreateDefaultParameters();
        Mesh Generate(ParameterSet parameters);
        bool IsLocal { get; }
    }
}
