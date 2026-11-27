using System;
using System.Collections;
using System.Collections.Generic;

namespace UnityEngine
{
    public class Object
    {
        public string name { get; set; } = string.Empty;
        public static void DestroyImmediate(Object obj) { }
    }

    public class ScriptableObject : Object
    {
        public static T CreateInstance<T>() where T : ScriptableObject, new() => new T();
    }

    public class Shader : Object
    {
        public bool isSupported { get; set; } = true;
    }

    [AttributeUsage(AttributeTargets.Class)]
    public sealed class CreateAssetMenuAttribute : Attribute
    {
        public string fileName { get; set; }
        public string menuName { get; set; }
    }

    [AttributeUsage(AttributeTargets.Field)]
    public sealed class HeaderAttribute : Attribute
    {
        public HeaderAttribute(string header) { }
    }

    [AttributeUsage(AttributeTargets.Field)]
    public sealed class TooltipAttribute : Attribute
    {
        public TooltipAttribute(string tooltip) { }
    }

    [AttributeUsage(AttributeTargets.Field)]
    public sealed class SerializeField : Attribute { }

    public struct Vector2
    {
        public float x, y;
        public Vector2(float x, float y) { this.x = x; this.y = y; }
    }

    public struct Rect
    {
        public float x, y, width, height;
        public Rect(float x, float y, float w, float h) { this.x = x; this.y = y; width = w; height = h; }
    }

    public struct Color
    {
        public float r, g, b, a;
        public Color(float r, float g, float b, float a = 1f)
        {
            this.r = r;
            this.g = g;
            this.b = b;
            this.a = a;
        }
        public static Color white => new Color(1f, 1f, 1f, 1f);
        public static Color black => new Color(0f, 0f, 0f, 1f);
        public static Color gray => new Color(0.5f, 0.5f, 0.5f, 1f);
    }

    public static class Mathf
    {
        public static float Clamp01(float v) => v < 0f ? 0f : (v > 1f ? 1f : v);
        public static int Clamp(int v, int min, int max) => v < min ? min : (v > max ? max : v);
        public static float Max(float a, float b) => a > b ? a : b;
        public static int Max(int a, int b) => a > b ? a : b;
    }

    public static class Application
    {
        public static bool isBatchMode => false;
    }

    public static class JsonUtility
    {
        public static string ToJson(object obj, bool prettyPrint = false) => "{}";
    }

    public static class Debug
    {
        public static void Log(object message) { }
        public static void LogWarning(object message) { }
        public static void LogError(object message) { }
    }

    public sealed class GUIContent
    {
        public static readonly GUIContent none = new GUIContent();
    }

    public sealed class GUIStyle
    {
        public GUIStyle() { }
        public GUIStyle(GUIStyle other) { }
    }

    public sealed class GUISkin
    {
        public GUIStyle box { get; set; } = new GUIStyle();
        public GUIStyle label { get; set; } = new GUIStyle();
    }

    public static class GUI
    {
        public static GUISkin skin { get; } = new GUISkin();
    }

    public sealed class GUILayoutOption { }

    public static class GUILayout
    {
        public static bool Button(string text, params GUILayoutOption[] options) => false;
        public static GUILayoutOption Height(float h) => new GUILayoutOption();
        public static GUILayoutOption Width(float w) => new GUILayoutOption();
    }
}

namespace UnityEngine.Rendering
{
    public struct PassIdentifier
    {
        public uint SubshaderIndex { get; }
        public uint PassIndex { get; }
        public PassIdentifier(uint subshaderIndex, uint passIndex)
        {
            SubshaderIndex = subshaderIndex;
            PassIndex = passIndex;
        }
    }

    public struct LocalKeyword
    {
        public string name { get; set; }
        public bool isValid { get; set; }
    }

    public struct ShaderKeyword
    {
        public string name { get; set; }
    }

    public struct ShaderKeywordSet
    {
        public ShaderKeyword[] Keywords { get; set; }
        public ShaderKeyword[] GetShaderKeywords() => Keywords ?? Array.Empty<ShaderKeyword>();
    }
}

namespace Unity.Pipeline.Commands
{
    [AttributeUsage(AttributeTargets.Method)]
    public sealed class CliCommandAttribute : Attribute
    {
        public bool MainThreadRequired { get; set; } = true;
        public string[] Tags { get; set; }
        public CliCommandAttribute(string name, string description = "") { }
        public CliCommandAttribute(string group, string name, string description = "") { }
    }

    [AttributeUsage(AttributeTargets.Parameter)]
    public sealed class CliArgAttribute : Attribute
    {
        public bool Required { get; set; }
        public CliArgAttribute(string name, string description = "") { }
    }
}

namespace UnityEditor
{
    public enum BuildTarget
    {
        StandaloneWindows64 = 19,
        iOS = 9,
        Android = 13
    }

    public enum MessageType
    {
        None,
        Info,
        Warning,
        Error
    }

    [AttributeUsage(AttributeTargets.Method)]
    public sealed class MenuItem : Attribute
    {
        public MenuItem(string itemName) { }
    }

    public static class EditorApplication
    {
        public static Action update;
        public static void Exit(int returnValue) { }
    }

    public static class AssemblyReloadEvents
    {
        public static Action beforeAssemblyReload;
    }

    public sealed class ShaderData
    {
        public sealed class ConstantBufferInfo
        {
            public string Name { get; set; }
            public int Size { get; set; }
        }

        public struct PreprocessedVariant
        {
            public bool Success { get; set; }
            public string PreprocessedCode { get; set; }
        }

        public struct VariantCompileInfo
        {
            public bool Success { get; set; }
            public ConstantBufferInfo[] ConstantBuffers { get; set; }
        }

        public sealed class Pass
        {
            public string Name { get; set; }
            public bool IsGrabPass { get; set; }
            public bool HasShaderStage(Rendering.ShaderType stage) => true;
            public PreprocessedVariant PreprocessVariant(Rendering.ShaderType stage, string[] keywords, Rendering.ShaderCompilerPlatform platform, BuildTarget target, bool stripLineDirectives) => default;
            public VariantCompileInfo CompileVariant(Rendering.ShaderType stage, string[] keywords, Rendering.ShaderCompilerPlatform platform, BuildTarget target) => default;
        }

        public sealed class Subshader
        {
            public int PassCount => 0;
            public Pass GetPass(int index) => null;
        }

        public int ActiveSubshaderIndex => 0;
        public int SubshaderCount => 0;
        public Subshader GetSubshader(int index) => null;
    }

    public static class ShaderUtil
    {
        public static ShaderData GetShaderData(UnityEngine.Shader shader) => null;
        public static UnityEngine.Rendering.LocalKeyword[] GetPassKeywords(UnityEngine.Shader shader, UnityEngine.Rendering.PassIdentifier passId) => Array.Empty<UnityEngine.Rendering.LocalKeyword>();
    }

    public class EditorWindow : UnityEngine.ScriptableObject
    {
        public UnityEngine.Vector2 minSize { get; set; }
        public UnityEngine.UIElements.VisualElement rootVisualElement { get; } = new UnityEngine.UIElements.VisualElement();
        public static T GetWindow<T>(string title) where T : EditorWindow, new() => new T();
        public void Show() { }
        public void Repaint() { }
    }

    public static class EditorStyles
    {
        public static UnityEngine.GUIStyle boldLabel { get; } = new UnityEngine.GUIStyle();
        public static UnityEngine.GUIStyle miniLabel { get; } = new UnityEngine.GUIStyle();
        public static UnityEngine.GUIStyle wordWrappedMiniLabel { get; } = new UnityEngine.GUIStyle();
        public static UnityEngine.GUIStyle helpBox { get; } = new UnityEngine.GUIStyle();
    }

    public static class EditorGUILayout
    {
        public static void Space(float width = 6f) { }
        public static void LabelField(string label, params object[] args) { }
        public static void HelpBox(string message, MessageType type) { }
        public static void BeginHorizontal() { }
        public static void EndHorizontal() { }
        public static void BeginVertical(params object[] args) { }
        public static void EndVertical() { }
        public static UnityEngine.Vector2 BeginScrollView(UnityEngine.Vector2 pos) => pos;
        public static void EndScrollView() { }
        public static Enum EnumPopup(string label, Enum selected) => selected;
    }

    public static class EditorGUIUtility
    {
        public static bool isProSkin => true;
        public static void PingObject(UnityEngine.Object obj) { }
    }

    public static class EditorUtility
    {
        public static string SaveFilePanel(string title, string directory, string defaultName, string extension) => string.Empty;
        public static void RevealInFinder(string path) { }
    }

    public static class Selection
    {
        public static UnityEngine.Object activeObject { get; set; }
    }

    public static class EditorUserBuildSettings
    {
        public static BuildTarget activeBuildTarget { get; set; } = BuildTarget.Android;
    }

    public static class AssetDatabase
    {
        public static string[] FindAssets(string filter) => Array.Empty<string>();
        public static string GUIDToAssetPath(string guid) => string.Empty;
        public static T LoadAssetAtPath<T>(string assetPath) where T : UnityEngine.Object => null;
        public static UnityEngine.Object LoadMainAssetAtPath(string assetPath) => null;
        public static string GetAssetPath(UnityEngine.Object asset) => string.Empty;
        public static void CreateAsset(UnityEngine.Object asset, string path) { }
        public static void ImportAsset(string path) { }
        public static void SaveAssets() { }
    }
}

namespace UnityEditor.Build
{
    public interface IOrderedCallback
    {
        int callbackOrder { get; }
    }

    public interface IPostprocessBuildWithReport : IOrderedCallback
    {
        void OnPostprocessBuild(Reporting.BuildReport report);
    }
}

namespace UnityEditor.Build.Reporting
{
    public struct BuildSummary
    {
        public BuildTarget platform;
    }

    public sealed class BuildReport
    {
        public BuildSummary summary;
    }
}

namespace UnityEditor.Rendering
{
    public enum ShaderType
    {
        Vertex = 1,
        Fragment = 2
    }

    public enum ShaderCompilerPlatform
    {
        GLES3x = 9,
        Vulkan = 18
    }

    public struct ShaderSnippetData
    {
        public string passName { get; set; }
    }

    public struct ShaderCompilerData
    {
        public UnityEngine.Rendering.ShaderKeywordSet shaderKeywordSet;
    }

    public interface IPreprocessShaders : Build.IOrderedCallback
    {
        void OnProcessShader(UnityEngine.Shader shader, ShaderSnippetData snippet, IList<ShaderCompilerData> data);
    }
}

namespace UnityEngine.UIElements
{
    public enum FlexDirection { Column, ColumnReverse, Row, RowReverse }
    public enum Align { Auto, FlexStart, Center, FlexEnd, Stretch }
    public enum Justify { FlexStart, Center, FlexEnd, SpaceBetween, SpaceAround }
    public enum Wrap { NoWrap, Wrap, WrapReverse }
    public enum WhiteSpace { Normal, NoWrap }
    public enum HelpBoxMessageType { None, Info, Warning, Error }
    public enum CollectionVirtualizationMethod { FixedHeight, DynamicHeight }
    public enum SelectionType { None, Single, Multiple }
    public enum AlternatingRowBackground { None, ContentOnly, All }

    public sealed class StyleSheet : UnityEngine.ScriptableObject { }

    public sealed class VisualElementStyleSheetSet
    {
        public void Add(StyleSheet styleSheet) { }
    }

    public sealed class Painter2D
    {
        public float lineWidth { get; set; }
        public UnityEngine.Color strokeColor { get; set; }
        public UnityEngine.Color fillColor { get; set; }
        public void BeginPath() { }
        public void MoveTo(UnityEngine.Vector2 pos) { }
        public void LineTo(UnityEngine.Vector2 pos) { }
        public void ClosePath() { }
        public void Stroke() { }
        public void Fill() { }
    }

    public sealed class MeshGenerationContext
    {
        public Painter2D painter2D { get; } = new Painter2D();
    }

    public struct Length
    {
        public float value { get; set; }
        public Length(float value) { this.value = value; }
        public static Length Percent(float value) => new Length(value);
        public static implicit operator Length(float v) => new Length(v);
    }

    public struct StyleLength
    {
        public Length value { get; set; }
        public StyleLength(Length v) { value = v; }
        public StyleLength(float v) { value = new Length(v); }
        public static implicit operator StyleLength(float v) => new StyleLength(v);
        public static implicit operator StyleLength(Length v) => new StyleLength(v);
    }

    public struct StyleFloat
    {
        public float value { get; set; }
        public StyleFloat(float v) { value = v; }
        public static implicit operator StyleFloat(float v) => new StyleFloat(v);
    }

    public struct StyleColor
    {
        public UnityEngine.Color value { get; set; }
        public StyleColor(UnityEngine.Color c) { value = c; }
        public static implicit operator StyleColor(UnityEngine.Color c) => new StyleColor(c);
    }

    public struct StyleEnum<T> where T : struct, Enum
    {
        public T value { get; set; }
        public StyleEnum(T v) { value = v; }
        public static implicit operator StyleEnum<T>(T v) => new StyleEnum<T>(v);
    }

    public sealed class IStyle
    {
        public StyleEnum<FlexDirection> flexDirection { get; set; }
        public StyleEnum<Align> alignItems { get; set; }
        public StyleEnum<Justify> justifyContent { get; set; }
        public StyleEnum<Wrap> flexWrap { get; set; }
        public StyleFloat flexGrow { get; set; }
        public StyleFloat flexShrink { get; set; }
        public StyleLength width { get; set; }
        public StyleLength height { get; set; }
        public StyleLength minWidth { get; set; }
        public StyleLength minHeight { get; set; }
        public StyleLength maxHeight { get; set; }
        public StyleLength marginTop { get; set; }
        public StyleLength marginBottom { get; set; }
        public StyleLength marginLeft { get; set; }
        public StyleLength marginRight { get; set; }
        public StyleLength paddingTop { get; set; }
        public StyleLength paddingBottom { get; set; }
        public StyleLength paddingLeft { get; set; }
        public StyleLength paddingRight { get; set; }
        public StyleLength borderTopWidth { get; set; }
        public StyleLength borderBottomWidth { get; set; }
        public StyleLength borderLeftWidth { get; set; }
        public StyleLength borderRightWidth { get; set; }
        public StyleColor backgroundColor { get; set; }
        public StyleColor borderTopColor { get; set; }
        public StyleColor borderBottomColor { get; set; }
        public StyleColor borderLeftColor { get; set; }
        public StyleColor borderRightColor { get; set; }
        public StyleColor color { get; set; }
        public StyleLength fontSize { get; set; }
        public StyleEnum<WhiteSpace> whiteSpace { get; set; }
    }

    public class VisualElement
    {
        private readonly List<VisualElement> _children = new List<VisualElement>();
        private readonly HashSet<string> _classes = new HashSet<string>(StringComparer.Ordinal);
        public string name { get; set; } = string.Empty;
        public string tooltip { get; set; } = string.Empty;
        public object userData { get; set; }
        public UnityEngine.Rect contentRect { get; set; } = new UnityEngine.Rect(0, 0, 320, 24);
        public Action<MeshGenerationContext> generateVisualContent { get; set; }
        public VisualElementStyleSheetSet styleSheets { get; set; } = new VisualElementStyleSheetSet();
        public IStyle style { get; } = new IStyle();
        public int childCount => _children.Count;
        public IReadOnlyList<VisualElement> Children => _children;
        public void Add(VisualElement child) { if (child != null) _children.Add(child); }
        public void Clear() => _children.Clear();
        public void AddToClassList(string className) { if (!string.IsNullOrEmpty(className)) _classes.Add(className); }
        public void MarkDirtyRepaint() { }
    }

    public sealed class Column
    {
        public string name { get; set; }
        public string title { get; set; }
        public Length width { get; set; }
        public Length minWidth { get; set; }
        public bool stretchable { get; set; }
        public Func<VisualElement> makeCell { get; set; }
        public Action<VisualElement, int> bindCell { get; set; }
    }

    public sealed class Columns
    {
        private readonly List<Column> _cols = new List<Column>();
        public int Count => _cols.Count;
        public void Add(Column c) { if (c != null) _cols.Add(c); }
    }

    public class MultiColumnListView : VisualElement
    {
        public float fixedItemHeight { get; set; } = 24f;
        public CollectionVirtualizationMethod virtualizationMethod { get; set; }
        public SelectionType selectionType { get; set; }
        public AlternatingRowBackground showAlternatingRowBackgrounds { get; set; }
        public Columns columns { get; set; } = new Columns();
        public IList itemsSource { get; set; }
        public void Rebuild() { }
    }

    public class Label : VisualElement
    {
        public string text { get; set; }
        public Label() : this(string.Empty) { }
        public Label(string text) { this.text = text ?? string.Empty; }
    }

    public class Button : VisualElement
    {
        public event Action clicked;
        public string text { get; set; }
        public Button() : this(null) { }
        public Button(Action clickEvent) { if (clickEvent != null) clicked += clickEvent; }
        public void InvokeClick() => clicked?.Invoke();
    }

    public sealed class ChangeEvent<T>
    {
        public T previousValue { get; set; }
        public T newValue { get; set; }
    }

    public delegate void EventCallback<in TEventType>(TEventType evt);

    public class TextField : VisualElement
    {
        private string _value = string.Empty;
        private EventCallback<ChangeEvent<string>> _callback;
        public string label { get; set; }
        public string value
        {
            get => _value;
            set
            {
                string prev = _value;
                _value = value ?? string.Empty;
                _callback?.Invoke(new ChangeEvent<string> { previousValue = prev, newValue = _value });
            }
        }
        public TextField() : this(string.Empty) { }
        public TextField(string label) { this.label = label; }
        public void SetValueWithoutNotify(string newValue) { _value = newValue ?? string.Empty; }
        public void RegisterValueChangedCallback(EventCallback<ChangeEvent<string>> callback) { _callback += callback; }
    }

    public class ScrollView : VisualElement { }

    public class ProgressBar : VisualElement
    {
        public string title { get; set; }
        public float lowValue { get; set; } = 0f;
        public float highValue { get; set; } = 100f;
        public float value { get; set; }
    }

    public class HelpBox : VisualElement
    {
        public string text { get; set; }
        public HelpBoxMessageType messageType { get; set; }
        public HelpBox() { }
        public HelpBox(string text, HelpBoxMessageType messageType)
        {
            this.text = text;
            this.messageType = messageType;
        }
    }
}
