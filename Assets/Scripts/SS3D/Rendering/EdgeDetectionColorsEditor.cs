#if UNITY_EDITOR

using UnityEditor;
using UnityEngine;

namespace SS3D.Rendering
{
	[CustomEditor (typeof(EdgeDetectionColor))]
	class EdgeDetectionColorsEditor : Editor
	{
		SerializedObject _serObj;
		
		SerializedProperty _mode;
		SerializedProperty _sensitivityDepth;
		SerializedProperty _sensitivityNormals;
		
		SerializedProperty _lumThreshhold;
		
		SerializedProperty _edgesOnly;
		SerializedProperty _edgesOnlyBgColor;
		
		SerializedProperty _edgeExp;
		SerializedProperty _sampleDist;
		
		SerializedProperty _edgesColor;
		
		
		void OnEnable () {
			_serObj = new SerializedObject (target);
			
			_mode = _serObj.FindProperty("mode");
			
			_sensitivityDepth = _serObj.FindProperty("sensitivityDepth");
			_sensitivityNormals = _serObj.FindProperty("sensitivityNormals");
			
			_lumThreshhold = _serObj.FindProperty("lumThreshhold");
			
			_edgesOnly = _serObj.FindProperty("edgesOnly");
			_edgesOnlyBgColor = _serObj.FindProperty("edgesOnlyBgColor");
			_edgesColor = _serObj.FindProperty("edgesColor");
			_edgeExp = _serObj.FindProperty("edgeExp");
			_sampleDist = _serObj.FindProperty("sampleDist");
		}
		
		
		public override void OnInspectorGUI () {
			_serObj.Update ();
			
			GUILayout.Label("Detects spatial differences and converts into black outlines", EditorStyles.miniBoldLabel);
			GUILayout.Label("Works for triangle depth and robert cross only", EditorStyles.miniBoldLabel);
			EditorGUILayout.PropertyField (_mode, new GUIContent("Mode"));
			
			if (_mode.intValue < 2) {
				EditorGUILayout.PropertyField (_sensitivityDepth, new GUIContent(" Depth Sensitivity"));
				EditorGUILayout.PropertyField (_sensitivityNormals, new GUIContent(" Normals Sensitivity"));
			}
			else if (_mode.intValue < 4) {
				EditorGUILayout.PropertyField (_edgeExp, new GUIContent(" Edge Exponent"));
			}
			else {
				// lum based mode
				EditorGUILayout.PropertyField (_lumThreshhold, new GUIContent(" Luminance Threshold"));
			}
			
			EditorGUILayout.PropertyField (_sampleDist, new GUIContent(" Sample Distance"));
			
			EditorGUILayout.Separator ();
			
			GUILayout.Label ("Background Options");
			_edgesOnly.floatValue = EditorGUILayout.Slider (" Edges only", _edgesOnly.floatValue, 0.0f, 1.0f);
			EditorGUILayout.PropertyField (_edgesOnlyBgColor, new GUIContent ("Bg Color"));
			EditorGUILayout.PropertyField (_edgesColor, new GUIContent (" Edge Color"));
			
			_serObj.ApplyModifiedProperties();
		}
	}
}

#endif