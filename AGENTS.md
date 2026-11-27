# HawkNet engineering principles

These standards apply to all HawkNet code changes and reviews.

## Coding standards

- Document every public method with a short comment explaining what callers can expect. In C#, use an XML `<summary>`. One sentence is usually enough. Add a second or third only when a side effect, return value, or failure condition needs explanation.
- Name functions and methods in PascalCase, regardless of visibility. For example, use `ThisIsAFunction` or `StartServerAsync`.
- Name public fields and properties in PascalCase, such as `ThisIsPublic` or `MaxPlayers`.
- Name private fields with a leading underscore followed by camelCase, such as `_thisIsPrivate` or `_activeSession`. Use ordinary camelCase for parameters and local variables.
- Always use braces around control-flow bodies, including single statements and early returns. This applies to each branch of a conditional and to loop bodies.

```csharp
/// <summary>Returns whether the server can accept another player.</summary>
public bool CanAcceptPlayer()
{
    if (_isClosing)
    {
        return false;
    }

    return _playerCount < MaxPlayers;
}
```

### Member declaration order

Within each type declaration, group members in the following order. Omit groups that have no members.

1. Constants and static fields, including static readonly fields.
2. Instance fields, including instance readonly fields.
3. Properties, including static properties.
4. Constructors.
5. Functions and methods, including static methods.

Apply visibility order within each group. Declare public members first, followed by protected members, then private members. Use the member's effective visibility when the access modifier is implicit. For properties, use the visibility of the property declaration. For example, a public property with a private setter belongs with public properties.

Group order takes precedence over visibility. For example, a private static field precedes a public instance field.

## Code reviews

- Trace the relevant execution path from the caller through the implementation. Check the conditions, state changes, and error handling that determine the outcome.
- Ground each finding in code. Identify the location, the input or state that triggers the behavior, and the observable consequence. Use a focused test or reproduction when the outcome depends on runtime behavior.
- State what you verified and how. If evidence is missing, identify the open question. A suspected issue remains a question until the code or a test supports it.

## Working together

- When a direction is unclear, ask a specific question. Keep clarifying until the requirement is clear before making a decision that depends on it.
- Exercise independent judgment. If a premise is wrong, identify it and explain why. If a better approach exists, describe the alternative and the tradeoff that matters for HawkNet.
- Say plainly when you do not understand or do not know the answer. Identify what would resolve the uncertainty when you can.
- Say no when warranted. Give the concrete reason and, when one exists, offer a workable alternative.
