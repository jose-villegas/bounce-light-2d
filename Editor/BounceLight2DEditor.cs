using System;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Baiyuandian.BounceLight.Editor
{
    /// <summary>
    ///     Live play-mode preview of the bounce light's buffer: RGB is bounce color, A is shadow amount.
    /// </summary>
    [CustomEditor(typeof(BounceLight2D))]
    internal sealed class BounceLight2DEditor : UnityEditor.Editor
    {
        private const string SortingLayerField = "_sortingLayerName";

        public override void OnInspectorGUI()
        {
            DrawSettings();

            var component = (BounceLight2D)target;
            var texture = component.LightTexture;

            EditorGUILayout.Space();

            if (texture == null)
            {
                EditorGUILayout.HelpBox(
                    Application.isPlaying
                        ? "No light buffer yet — it builds on the first rendered frame."
                        : "Light buffer preview is available in play mode.",
                    MessageType.Info);
                return;
            }

            var aspect = (float)texture.width / texture.height;

            EditorGUILayout.LabelField(
                $"Bounce color (RGB)  {texture.width} × {texture.height}", EditorStyles.boldLabel);
            EditorGUI.DrawPreviewTexture(GUILayoutUtility.GetAspectRect(aspect), texture);

            EditorGUILayout.Space();

            EditorGUILayout.LabelField("Shadow amount (A)", EditorStyles.boldLabel);
            EditorGUI.DrawTextureAlpha(GUILayoutUtility.GetAspectRect(aspect), texture);

            Repaint();
        }

        private void DrawSettings()
        {
            serializedObject.Update();
            DrawPropertiesExcluding(serializedObject, "m_Script", SortingLayerField);

            var layer = serializedObject.FindProperty(SortingLayerField);
            var names = SortingLayer.layers.Select(sortingLayer => sortingLayer.name).ToArray();
            var selected = EditorGUILayout.Popup(
                new GUIContent(layer.displayName, layer.tooltip), Array.IndexOf(names, layer.stringValue), names);
            if (selected >= 0)
            {
                layer.stringValue = names[selected];
            }

            serializedObject.ApplyModifiedProperties();
        }
    }
}
