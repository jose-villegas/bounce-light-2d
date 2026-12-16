using UnityEditor;
using UnityEngine;

namespace Baiyuandian.BounceLight.Editor
{
    /// <summary>
    ///     Live play-mode preview of the scene capture on the
    ///     <see cref="SceneCapture"/> inspector — for judging the downscale by eye.
    /// </summary>
    [CustomEditor(typeof(SceneCapture))]
    internal sealed class SceneCaptureEditor : UnityEditor.Editor
    {
        private static Material _opaquePreviewMaterial;

        // Ignores alpha so the near-zero coverage mask doesn't blend the RGB away.
        private static Material OpaquePreviewMaterial =>
            _opaquePreviewMaterial ??= new Material(Shader.Find("Unlit/Texture"));

        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();

            var component = (SceneCapture)target;
            var texture = component.CaptureTexture;

            EditorGUILayout.Space();

            if (texture == null)
            {
                EditorGUILayout.HelpBox(
                    Application.isPlaying
                        ? "No capture yet — it renders once something acquires it."
                        : "Capture preview is available in play mode.",
                    MessageType.Info);
                return;
            }

            EditorGUILayout.LabelField($"Capture  {texture.width} × {texture.height}", EditorStyles.boldLabel);

            var aspect = (float)texture.width / texture.height;
            var rect = GUILayoutUtility.GetAspectRect(aspect);
            EditorGUI.DrawPreviewTexture(rect, texture, OpaquePreviewMaterial);

            Repaint();
        }
    }
}
