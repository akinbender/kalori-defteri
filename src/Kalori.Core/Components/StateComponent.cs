using Kalori.Core.Services;
using Microsoft.AspNetCore.Components;

namespace Kalori.Core.Components;

/// <summary>Durum her değiştiğinde yeniden çizilen bileşen tabanı.</summary>
public abstract class StateComponent : ComponentBase, IDisposable
{
    [Inject] protected AppState State { get; set; } = default!;
    [Inject] protected IPlatform Platform { get; set; } = default!;

    protected override void OnInitialized() => State.Changed += OnStateChanged;

    void OnStateChanged() => InvokeAsync(StateHasChanged);

    public virtual void Dispose() => State.Changed -= OnStateChanged;
}
