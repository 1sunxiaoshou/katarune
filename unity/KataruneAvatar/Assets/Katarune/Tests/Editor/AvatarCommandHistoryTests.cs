using System;
using NUnit.Framework;

namespace Katarune.Avatar.Tests
{
    public sealed class AvatarCommandHistoryTests
    {
        [Test]
        public void ACommandRunsOnceAndKeepsItsFirstTerminalResponse()
        {
            var history = new AvatarCommandHistory();
            Assert.That(history.Begin("test", out _));
            Assert.That(history.Begin("test", out var pending), Is.False);
            Assert.That(pending, Is.Null);
            Assert.That(history.Complete("test", "cancelled"));
            Assert.That(history.Complete("test", "completed"), Is.False);
            Assert.That(history.Begin("test", out var result), Is.False);
            Assert.That(result, Is.EqualTo("cancelled"));
        }

        [Test]
        public void AdmissionIsBoundedAndDoesNotLoseAcceptedWork()
        {
            var history = new AvatarCommandHistory();
            for (var i = 0; i < 256; i++) Assert.That(history.Begin(i.ToString(), out _));
            Assert.Throws<InvalidOperationException>(() => history.Begin("new", out _));
            for (var i = 0; i < 256; i++) Assert.That(history.Complete(i.ToString(), "done"));
            Assert.That(history.Begin("new", out _));
        }
    }
}
