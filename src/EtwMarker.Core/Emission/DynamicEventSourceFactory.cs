using System.Diagnostics.Tracing;
using System.Globalization;
using System.Reflection;
using System.Reflection.Emit;

namespace EtwMarker.Core;

/// <summary>
/// 为 .NET 8 生成一个最小 EventSource 子类：用 EventSourceAttribute 指定运行时名称/GUID，
/// 并转发 OnEventCommand 启用/停用通知。事件写入由 EtwMarkerEmitter 通过公开的自描述 Write 完成。
/// 仅在运行时生成轻量类型，不写磁盘、不加载外部程序集，也不依赖第三方包。
/// </summary>
internal static class DynamicEventSourceFactory
{
    private static int s_typeSequence;

    public static EventSource Create(
        string providerName,
        Guid providerGuid,
        Action<EventSource, EventCommandEventArgs> onEventCommand)
    {
        var assemblyName = new AssemblyName("EtwMarker.DynamicProviders");
        var assembly = AssemblyBuilder.DefineDynamicAssembly(assemblyName, AssemblyBuilderAccess.Run);
        var module = assembly.DefineDynamicModule(assemblyName.Name!);
        var typeName = "EtwMarker.DynamicEventSource." +
                       Interlocked.Increment(ref s_typeSequence).ToString(CultureInfo.InvariantCulture);
        var typeBuilder = module.DefineType(
            typeName,
            TypeAttributes.Public | TypeAttributes.Sealed | TypeAttributes.Class,
            typeof(EventSource));

        ApplyProviderIdentity(typeBuilder, providerName, providerGuid);
        var callbackField = typeBuilder.DefineField(
            "_onEventCommand",
            typeof(Action<EventSource, EventCommandEventArgs>),
            FieldAttributes.Private);
        DefineConstructor(typeBuilder, callbackField);
        DefineEventCommandOverride(typeBuilder, callbackField);

        var emittedType = typeBuilder.CreateType()
                          ?? throw new InvalidOperationException("无法生成动态 EventSource 类型。");
        return (EventSource)Activator.CreateInstance(
            emittedType,
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
            binder: null,
            args: [onEventCommand],
            culture: null)!;
    }

    private static void ApplyProviderIdentity(TypeBuilder typeBuilder, string providerName, Guid providerGuid)
    {
        var attributeConstructor = typeof(EventSourceAttribute).GetConstructor(Type.EmptyTypes)
                                   ?? throw new MissingMethodException(typeof(EventSourceAttribute).FullName, ".ctor");
        var nameProperty = typeof(EventSourceAttribute).GetProperty(nameof(EventSourceAttribute.Name))
                           ?? throw new MissingMemberException(typeof(EventSourceAttribute).FullName, "Name");
        var guidProperty = typeof(EventSourceAttribute).GetProperty(nameof(EventSourceAttribute.Guid))
                           ?? throw new MissingMemberException(typeof(EventSourceAttribute).FullName, "Guid");
        var attribute = new CustomAttributeBuilder(
            attributeConstructor,
            [],
            [nameProperty, guidProperty],
            [providerName, providerGuid.ToString("D")]);
        typeBuilder.SetCustomAttribute(attribute);
    }

    private static void DefineConstructor(TypeBuilder typeBuilder, FieldBuilder callbackField)
    {
        // EventSource 的保护无参构造函数会读取生成类型上的 EventSourceAttribute(Name, Guid)。
        var baseConstructor = typeof(EventSource).GetConstructor(
                                  BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
                                  binder: null,
                                  Type.EmptyTypes,
                                  modifiers: null)
                              ?? throw new MissingMethodException(typeof(EventSource).FullName, ".ctor");
        var constructor = typeBuilder.DefineConstructor(
            MethodAttributes.Public | MethodAttributes.HideBySig | MethodAttributes.SpecialName |
            MethodAttributes.RTSpecialName,
            CallingConventions.Standard,
            [typeof(Action<EventSource, EventCommandEventArgs>)]);

        var il = constructor.GetILGenerator();
        il.Emit(OpCodes.Ldarg_0);
        il.Emit(OpCodes.Call, baseConstructor);
        il.Emit(OpCodes.Ldarg_0);
        il.Emit(OpCodes.Ldarg_1);
        il.Emit(OpCodes.Stfld, callbackField);
        il.Emit(OpCodes.Ret);
    }

    private static void DefineEventCommandOverride(TypeBuilder typeBuilder, FieldBuilder callbackField)
    {
        var baseMethod = typeof(EventSource).GetMethod(
                             "OnEventCommand",
                             BindingFlags.Instance | BindingFlags.NonPublic,
                             binder: null,
                             [typeof(EventCommandEventArgs)],
                             modifiers: null)
                         ?? throw new MissingMethodException(typeof(EventSource).FullName, "OnEventCommand");
        var invoke = typeof(Action<EventSource, EventCommandEventArgs>).GetMethod(nameof(Action<EventSource, EventCommandEventArgs>.Invoke))!;

        var method = typeBuilder.DefineMethod(
            "OnEventCommand",
            MethodAttributes.Family | MethodAttributes.Virtual | MethodAttributes.HideBySig |
            MethodAttributes.ReuseSlot,
            typeof(void),
            [typeof(EventCommandEventArgs)]);
        typeBuilder.DefineMethodOverride(method, baseMethod);

        var il = method.GetILGenerator();
        var returnLabel = il.DefineLabel();
        il.Emit(OpCodes.Ldarg_0);
        il.Emit(OpCodes.Ldfld, callbackField);
        il.Emit(OpCodes.Brfalse_S, returnLabel);
        il.Emit(OpCodes.Ldarg_0);
        il.Emit(OpCodes.Ldfld, callbackField);
        il.Emit(OpCodes.Ldarg_0);
        il.Emit(OpCodes.Ldarg_1);
        il.Emit(OpCodes.Callvirt, invoke);
        il.MarkLabel(returnLabel);
        il.Emit(OpCodes.Ret);
    }
}
