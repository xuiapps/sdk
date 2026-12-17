using Xui.Apps.DemoApp.Pages.Tasks;

namespace Xui.Tests.DemoApp;

public class TaskBookTest
{
    [Fact]
    public void ShoppingTripSurvivesRestartWithStableItemIdentity()
    {
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            var path = Path.Combine(dir.FullName, "tasks.json");
            var book = new TaskBook(path);
            var trip = book.Add("Market", TaskProfile.Shopping);
            book.AddStep(trip.Id, "Milk", "1 L", "Dairy");
            var milk = Assert.Single(book.Find(trip.Id).Steps);
            book.EditStep(trip.Id, milk.Id, "Oat milk", "2 L", "Dairy");
            book.ToggleStep(trip.Id, milk.Id);
            var reopened = new TaskBook(path);
            var task = reopened.Find(trip.Id);
            Assert.False(task.Done);
            Assert.Equal(new TaskStep(milk.Id, "Oat milk", "2 L", "Dairy", true), Assert.Single(task.Steps));
            reopened.Toggle(trip.Id);
            Assert.True(new TaskBook(path).Find(trip.Id).Done);
            reopened.Remove(trip.Id);
            Assert.Empty(new TaskBook(path).Entries);
        }
        finally { dir.Delete(true); }
    }
}
