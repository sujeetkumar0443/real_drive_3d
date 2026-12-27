using NUnit.Framework;
using RealDrive.Core;
using UnityEngine.InputSystem;

namespace RealDrive.Tests
{
    public class InputServiceTests : InputTestFixture
    {
        InputService _input;
        Keyboard _kb;

        public override void Setup()
        {
            base.Setup();
            _kb = InputSystem.AddDevice<Keyboard>();
            _input = new InputService();
        }

        public override void TearDown()
        {
            _input.Dispose();
            base.TearDown();
        }

        [Test] public void NoKeys_AllZero()
        {
            _input.Poll();
            Assert.AreEqual(0f, _input.Drive.Steering);
            Assert.AreEqual(0f, _input.Drive.Throttle);
            Assert.AreEqual(0f, _input.Drive.Brake);
            Assert.IsFalse(_input.Drive.Handbrake);
        }

        [Test] public void W_GivesThrottle_S_GivesBrake()
        {
            Press(_kb.wKey); _input.Poll();
            Assert.AreEqual(1f, _input.Drive.Throttle);
            Release(_kb.wKey); Press(_kb.sKey); _input.Poll();
            Assert.AreEqual(0f, _input.Drive.Throttle);
            Assert.AreEqual(1f, _input.Drive.Brake);
        }

        [Test] public void A_And_D_SteerLeftAndRight()
        {
            Press(_kb.aKey); _input.Poll();
            Assert.AreEqual(-1f, _input.Drive.Steering);
            Release(_kb.aKey); Press(_kb.dKey); _input.Poll();
            Assert.AreEqual(1f, _input.Drive.Steering);
        }

        [Test] public void ArrowKeys_Work_AndSpaceIsHandbrake()
        {
            Press(_kb.leftArrowKey); Press(_kb.upArrowKey); Press(_kb.spaceKey); _input.Poll();
            Assert.AreEqual(-1f, _input.Drive.Steering);
            Assert.AreEqual(1f, _input.Drive.Throttle);
            Assert.IsTrue(_input.Drive.Handbrake);
        }

        [Test] public void Gamepad_StickAndTriggers()
        {
            var pad = InputSystem.AddDevice<Gamepad>();
            Set(pad.leftStick, new UnityEngine.Vector2(0.5f, 0f));
            Set(pad.rightTrigger, 0.8f);
            Set(pad.leftTrigger, 0.3f);
            _input.Poll();
            Assert.AreEqual(0.5f, _input.Drive.Steering, 0.05f);
            Assert.AreEqual(0.8f, _input.Drive.Throttle, 0.01f);
            Assert.AreEqual(0.3f, _input.Drive.Brake, 0.01f);
        }

        [Test] public void TouchOverride_MergesWithKeyboard_AndClears()
        {
            Press(_kb.wKey);
            _input.SetTouchOverride(new DriveInput(-0.5f, 0.2f, 0.3f, false));
            _input.Poll();
            Assert.AreEqual(-0.5f, _input.Drive.Steering, 1e-5f);   // touch steering, keyboard has none
            Assert.AreEqual(1f, _input.Drive.Throttle, 1e-5f);      // keyboard W is stronger than touch 0.2
            Assert.AreEqual(0.3f, _input.Drive.Brake, 1e-5f);       // touch brake
            _input.ClearTouchOverride();
            _input.Poll();
            Assert.AreEqual(0f, _input.Drive.Steering);
            Assert.AreEqual(0f, _input.Drive.Brake);
        }

        [Test] public void TouchOnly_WorksWithoutKeyboard()
        {
            _input.SetTouchOverride(new DriveInput(0.6f, 1f, 0f, true));
            _input.Poll();
            Assert.AreEqual(0.6f, _input.Drive.Steering, 1e-5f);
            Assert.AreEqual(1f, _input.Drive.Throttle);
            Assert.IsTrue(_input.Drive.Handbrake);
        }

        [Test] public void InjectedCommands_AppearOnNextPoll_ThenClear()
        {
            _input.InjectCommands(DriveCommands.CycleCamera | DriveCommands.ToggleHeadlights);
            Assert.AreEqual(DriveCommands.None, _input.Commands);
            _input.Poll();
            Assert.AreNotEqual(DriveCommands.None, _input.Commands & DriveCommands.CycleCamera);
            Assert.AreNotEqual(DriveCommands.None, _input.Commands & DriveCommands.ToggleHeadlights);
            _input.Poll();
            Assert.AreEqual(DriveCommands.None, _input.Commands);
        }

        [Test] public void InjectPause_SetsPausePressedForOnePoll()
        {
            _input.InjectPause(); _input.Poll();
            Assert.IsTrue(_input.PausePressed);
            _input.Poll();
            Assert.IsFalse(_input.PausePressed);
        }

        [Test] public void Keyboard_V_CyclesCamera_F1_F2_Toggles()
        {
            Press(_kb.vKey); _input.Poll();
            Assert.AreNotEqual(DriveCommands.None, _input.Commands & DriveCommands.CycleCamera);
            Release(_kb.vKey);
            Press(_kb.f1Key); _input.Poll();
            Assert.AreNotEqual(DriveCommands.None, _input.Commands & DriveCommands.ToggleTouchUi);
            Release(_kb.f1Key);
            Press(_kb.f2Key); _input.Poll();
            Assert.AreNotEqual(DriveCommands.None, _input.Commands & DriveCommands.ToggleDevReadout);
        }

        [Test] public void Commands_ReportOneShotPresses()
        {
            Press(_kb.eKey); _input.Poll();
            Assert.AreNotEqual(DriveCommands.None, _input.Commands & DriveCommands.ShiftUp);
            Release(_kb.eKey);
            Press(_kb.tKey); _input.Poll();
            Assert.AreNotEqual(DriveCommands.None, _input.Commands & DriveCommands.ToggleTransmission);
            Release(_kb.tKey);
            Press(_kb.lKey); _input.Poll();
            Assert.AreNotEqual(DriveCommands.None, _input.Commands & DriveCommands.ToggleHeadlights);
        }

        [Test] public void Commands_ClearOnNextPoll()
        {
            Press(_kb.rKey); _input.Poll();
            Assert.AreNotEqual(DriveCommands.None, _input.Commands & DriveCommands.ResetVehicle);
            Release(_kb.rKey); _input.Poll();
            Assert.AreEqual(DriveCommands.None, _input.Commands);
        }

        [Test] public void DriveInput_ClampsRanges()
        {
            var d = new DriveInput(5f, 3f, -1f, false);
            Assert.AreEqual(1f, d.Steering);
            Assert.AreEqual(1f, d.Throttle);
            Assert.AreEqual(0f, d.Brake);
        }
    }
}
