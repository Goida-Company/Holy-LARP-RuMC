using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using Content.Client._RuCM.Kaban;
using Content.IntegrationTests._RuCM.Qualifications;
using Content.IntegrationTests.Fixtures;
using Content.Shared._RuCM.Kaban;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Maths;

namespace Content.IntegrationTests._RuCM.Kaban;

// CMU14: drive real controls on one headless client, capturing requests before they reach the network.
[TestFixture, NonParallelizable]
public sealed class KabanWindowTests : GameTest
{
    [Test]
    public async Task StoreAndAdminFormsRequireCurrentConsentAndPreservePendingOperations()
    {
        await Client.WaitAssertion(() =>
        {
            CheckStore();
            CheckManager();
            CheckHistory();
        });
    }

    private static void CheckHistory()
    {
        using var window = new KabanWindow(_ => Assert.Fail("Filtering local receipts must not send requests."));
        var debit = Guid.NewGuid();
        var credit = Guid.NewGuid();
        window.Update(new KabanState
        {
            Products = [new("priority3", 60, true, "")],
            Balance = 0,
            History =
            [
                new(debit, DateTime.UtcNow.Ticks, "purchase:priority3", -60, 0),
                new(credit, DateTime.UtcNow.AddHours(-1).Ticks, "manager-adjustment:[test] " +
                    string.Join(" ", Enumerable.Repeat("Development", 16)), 60, 60),
            ],
        });
        Click(window, "Nav-history");
        Click(window, "History-debit");
        Assert.That(Descendants(window).Any(c => c.Name == "Receipt-" + credit), Is.False);
        Click(window, "Receipt-" + debit);
        Click(window, "History-credit");
        Assert.That(Descendants(window).Any(c => c.Name == "Receipt-" + debit), Is.False);
        Click(window, "Receipt-" + credit);
        var line = Find<Control>(window, "Transaction-" + credit);
        var expand = Find<Button>(window, "Receipt-" + credit);
        Assert.That(expand.GlobalPixelPosition.X + expand.PixelSize.X,
            Is.LessThanOrEqualTo(line.GlobalPixelPosition.X + line.PixelSize.X + 1));
        Assert.That(expand.PixelSize.X, Is.GreaterThan(80));
    }

    private static void CheckStore()
    {
        var sent = new List<KabanRequest>();
        using var window = new KabanWindow(sent.Add);
        var view = new KabanState
        {
            Viewer = Guid.NewGuid(),
            Balance = 300,
            Products =
            [
                new("discord", 300, true, ""),
                new("voice", 600, true, ""),
                new("priority3", 60, false, "cmu-kaban-priorities-disabled"),
            ],
        };

        window.Update(view);
        Click(window, "ShopAffordable");
        Assert.That(Descendants(window).Where(c => c.Name?.StartsWith("Card-", StringComparison.Ordinal) == true)
            .Select(c => c.Name), Is.EquivalentTo(new[] { "Card-discord" }));

        Click(window, "Product-discord");
        Edit(window, "PurchaseText", "Bravo");
        Edit(window, "PurchaseCategory", "AABBCC");
        Click(window, "PurchaseConfirm");
        Assert.That(Find<Button>(window, "PurchaseSubmit").Disabled, Is.False);

        // Both replacements are valid. Only stale consent can block submission.
        Edit(window, "PurchaseText", "Delta");
        Assert.That(Find<CheckBox>(window, "PurchaseConfirm").Pressed, Is.False);
        Assert.That(Find<Button>(window, "PurchaseSubmit").Disabled, Is.True);
        Click(window, "PurchaseConfirm");
        Edit(window, "PurchaseCategory", "112233");
        Assert.That(Find<CheckBox>(window, "PurchaseConfirm").Pressed, Is.False);
        Assert.That(Find<Button>(window, "PurchaseSubmit").Disabled, Is.True);
        Click(window, "PurchaseConfirm");
        Click(window, "PurchaseSubmit");
        var operation = sent.Single().Operation;
        Assert.That(operation, Is.Not.EqualTo(Guid.Empty));

        view.Response = operation;
        view.Result = "cmu-kaban-busy";
        window.Update(view);
        Click(window, "PurchaseRetry");
        Assert.That(sent, Has.Count.EqualTo(2));
        foreach (var request in sent)
        {
            Assert.That(request.Operation, Is.EqualTo(operation));
            Assert.That(request.Action, Is.EqualTo(KabanAction.Purchase));
            Assert.That(request.Product, Is.EqualTo("discord"));
            Assert.That(request.Amount, Is.EqualTo(300));
            Assert.That(request.Text, Is.EqualTo("Delta"));
            Assert.That(request.Category, Is.EqualTo("112233"));
            Assert.That(request.Confirmed, Is.True);
        }

        view.Result = "cmu-kaban-ok";
        view.Balance = 0;
        window.Update(view);
        Assert.That(Descendants(window).Any(c => c.Name == "PurchaseRetry"), Is.False);
        Assert.That(sent, Has.Count.EqualTo(2));
    }

    private static void CheckManager()
    {
        var sent = new List<KabanRequest>();
        using var window = new KabanWindow(sent.Add);
        var target = Guid.NewGuid();
        var view = new KabanState
        {
            Viewer = Guid.NewGuid(),
            Manager = true,
            Senior = true,
            Accounts = new() { [target] = "Bravo" },
            Wallets = [new(target, 100, 100)],
            Products = [new("priority3", 60, false, "cmu-kaban-product-unavailable"), new("voice", 600, true, "")],
        };

        window.Update(view);
        Click(window, "Nav-admin");
        Assert.That(Find<LineEdit>(window, "ProductSettingsPrice").Text, Is.EqualTo("60"));
        Assert.That(Find<CheckBox>(window, "ProductSettingsDisabled").Pressed, Is.True);
        Edit(window, "ProductSettingsPrice", "75");
        Click(window, "ProductSettingsConfirm");
        view.Products.Reverse();
        window.Update(view);
        Assert.That(Find<OptionButton>(window, "ProductSettingsSelect").SelectedId, Is.EqualTo(1));
        Assert.That(Find<LineEdit>(window, "ProductSettingsPrice").Text, Is.EqualTo("75"));
        Assert.That(Find<CheckBox>(window, "ProductSettingsConfirm").Pressed, Is.False);
        Assert.That(Find<Button>(window, "ProductSettingsSave").Disabled, Is.True);

        Edit(window, "AdjustBalanceTarget", "Bravo");
        Edit(window, "AdjustBalanceDelta", "-101");
        Assert.That(Find<CheckBox>(window, "AdjustBalanceConfirm").Disabled, Is.True);
        Edit(window, "AdjustBalanceDelta", "-10");
        Click(window, "AdjustBalanceConfirm");
        Assert.That(Find<Button>(window, "AdjustBalanceSubmit").Disabled, Is.False);
        Edit(window, "AdjustBalanceDelta", "-20");
        Assert.That(Find<CheckBox>(window, "AdjustBalanceConfirm").Pressed, Is.False);
        Assert.That(Find<Button>(window, "AdjustBalanceSubmit").Disabled, Is.True);
        Click(window, "AdjustBalanceConfirm");
        Click(window, "AdjustBalanceSubmit");
        var adjustment = sent.Single();
        Assert.That(adjustment.Action, Is.EqualTo(KabanAction.CorrectBalance));
        Assert.That(adjustment.TargetName, Is.EqualTo("Bravo"));
        Assert.That(adjustment.Amount, Is.EqualTo(-20));
        Assert.That(adjustment.Confirmed, Is.True);

        view.Response = adjustment.Operation;
        view.Result = "cmu-kaban-insufficient";
        window.Update(view);
        Assert.That(Find<LineEdit>(window, "AdjustBalanceDelta").Text, Is.EqualTo("-20"));
        Assert.That(Find<CheckBox>(window, "AdjustBalanceConfirm").Pressed, Is.False);
        Assert.That(Find<Button>(window, "AdjustBalanceSubmit").Disabled, Is.True);
        Assert.That(sent, Has.Count.EqualTo(1));
    }

    private static void Click(KabanWindow window, string name)
    {
        // The detached window cannot rely on the frame update to propagate nested layout changes.
        foreach (var control in Descendants(window).Prepend(window))
        {
            control.InvalidateMeasure();
            control.InvalidateArrange();
        }

        var size = new Vector2(820, 580);
        window.SetSize = size;
        window.Measure(size);
        window.Arrange(new UIBox2(Vector2.Zero, size));
        var button = Find<BaseButton>(window, name);
        Assert.That(button.Disabled, Is.False, name);
        QualificationUiTests.Click(button);
    }

    private static void Edit(KabanWindow window, string name, string text)
        => Find<LineEdit>(window, name).SetText(text, invokeEvent: true);

    private static T Find<T>(Control window, string name) where T : Control
        => Descendants(window).OfType<T>().Single(c => c.Name == name);

    private static IEnumerable<Control> Descendants(Control parent)
    {
        foreach (var child in parent.Children)
        {
            yield return child;
            foreach (var nested in Descendants(child))
                yield return nested;
        }
    }
}
