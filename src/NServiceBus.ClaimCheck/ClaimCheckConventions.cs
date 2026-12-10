#nullable enable

namespace NServiceBus.ClaimCheck;

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Runtime.CompilerServices;
using Utils.Reflection;

/// <summary>
/// This class contains helper methods to extract and cache claim check properties from messages.
/// </summary>
public class ClaimCheckConventions
{
    readonly bool allowDynamicCode;

    /// <summary>
    /// Creates the claim check conventions.
    /// </summary>
    public ClaimCheckConventions()
    {
        var strictMode = AppContext.TryGetSwitch("NServiceBus.EnableStrictRegisteredOnlyMessageMetadata", out var isEnabled) && isEnabled;
        allowDynamicCode = RuntimeFeature.IsDynamicCodeSupported && !strictMode;
    }

    /// <summary>
    /// Returns true if the given property should be sent via the selected implementation of the claim check pattern.
    /// </summary>
    public bool IsClaimCheckProperty(PropertyInfo property)
    {
        ArgumentNullException.ThrowIfNull(property);
        try
        {
            return IsClaimCheckPropertyAction(property);
        }
        catch (Exception ex)
        {
            throw new Exception("Failed to evaluate if the Property matches the provided claim check convention. See inner exception for details.", ex);
        }
    }

    [UnconditionalSuppressMessage("Trimming", "IL2067",
        Justification = "In strict mode, claim check types must be preregistered.")]
    internal List<ClaimCheckPropertyInfo> GetClaimCheckProperties(Type messageType)
    {
        if (cache.TryGetValue(messageType, out var properties))
        {
            return properties;
        }

        if (allowDynamicCode)
        {
            properties = AddPropertiesForMessageType(messageType);
        }

        return properties ?? [];
    }

    /// <summary>
    /// Registers a message type to determine claim check properties at startup time.
    /// </summary>
    /// <typeparam name="TMessageType">The message type to register for claim check properties.</typeparam>
    public void RegisterClaimCheckMessage<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TMessageType>()
        => AddPropertiesForMessageType(typeof(TMessageType));

    List<ClaimCheckPropertyInfo> AddPropertiesForMessageType([DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] Type messageType)
    {
        var properties = GetPropertiesForMessageType(messageType);
        cache.TryAdd(messageType, properties);
        return properties;
    }

    List<ClaimCheckPropertyInfo> GetPropertiesForMessageType([DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] Type messageType)
    {
        var properties = new List<ClaimCheckPropertyInfo>();
        foreach (var propertyInfo in messageType.GetProperties())
        {
            if (IsClaimCheckProperty(propertyInfo))
            {
                properties.Add(new ClaimCheckPropertyInfo
                {
                    Name = propertyInfo.Name,
                    Type = propertyInfo.PropertyType,
                    Getter = DelegateFactory.CreateGet(propertyInfo),
                    Setter = DelegateFactory.CreateSet(propertyInfo)
                });
            }
        }

        return properties;
    }

    internal Func<PropertyInfo, bool> IsClaimCheckPropertyAction = p => typeof(IClaimCheckProperty).IsAssignableFrom(p.PropertyType) && typeof(IClaimCheckProperty) != p.PropertyType;

    readonly ConcurrentDictionary<Type, List<ClaimCheckPropertyInfo>> cache = new();
}