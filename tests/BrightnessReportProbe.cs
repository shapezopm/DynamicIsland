using DynamicIsland;

internal static class BrightnessReportProbe
{
    internal static int Run()
    {
        var gate = new BrightnessReportGate();
        void Expect(bool value, bool expected, string scenario)
        {
            if (value != expected) throw new InvalidOperationException(scenario);
            Console.WriteLine("OK " + scenario);
        }
        Expect(gate.Accept(1, 4, false, 1), false, "idle does not create an attempt");
        Expect(gate.Accept(1, 4, true, 10), true, "first brightness-up");
        Expect(gate.Accept(1, 4, true, 10), false, "same-batch duplicate");
        Expect(gate.Accept(1, 5, false, 16), false, "unrelated report ID");
        Expect(gate.Accept(1, 4, true, 17), false, "unrelated report did not re-arm");
        Expect(gate.Accept(2, 4, true, 20), true, "second device independent");
        Expect(gate.Accept(1, 4, true, 90), true, "held key refreshes after debounce");
        Expect(gate.Accept(1, 4, true, 1010), true, "new attempt without release");
        Expect(gate.Accept(1, 4, false, 1020), false, "release never displays HUD");
        Expect(gate.Accept(1, 4, true, 1030), true, "real release allows rapid second tap");
        gate.Forget(1);
        Expect(gate.Accept(1, 4, true, 1040), true, "reconnected device rearmed");
        gate.Clear();
        Expect(gate.Accept(1, 4, true, 1050), true, "disposal clears input history");
        var cue = new BrightnessCueGate();
        Expect(cue.Accept(BrightnessCueSource.Reading, null, 100, 0), false, "initial 100 reading stays silent");
        Expect(cue.Accept(BrightnessCueSource.Notification, null, 100, 2), false, "notification before initial reading stays silent");
        Expect(cue.Accept(BrightnessCueSource.Notification, 99, 100, 4), false, "notification cannot jump a known reading");
        Expect(cue.Accept(BrightnessCueSource.Reading, 99, 100, 10), true, "arrival at the cap pushes once");
        Expect(cue.Accept(BrightnessCueSource.Notification, 100, 100, 30), false, "cap notification deduped across polling");
        Expect(cue.Accept(BrightnessCueSource.Hid, 100, 100, 40), false, "cap HID duplicate deduped");
        Expect(cue.Accept(BrightnessCueSource.Reading, 100, 100, 1000), false, "unchanged poll never pushes");
        Expect(cue.Accept(BrightnessCueSource.Notification, 100, 99, 1001), false, "notification below cap never pushes");
        Expect(cue.Accept(BrightnessCueSource.Notification, 100, 100, 1010), true, "real notification at previously known 100 pushes");
        Expect(cue.Accept(BrightnessCueSource.Hid, 100, 100, 1040), false, "WMI-first HID duplicate");
        Expect(cue.Accept(BrightnessCueSource.Notification, 100, 100, 1109), false, "WMI burst is coalesced");
        Expect(cue.Accept(BrightnessCueSource.Notification, 100, 100, 1110), true, "a later real notification pushes again");
        Expect(cue.Accept(BrightnessCueSource.Hid, 98, 100, 1600), false, "HID cannot push below cap");
        Expect(cue.Accept(BrightnessCueSource.Hid, 100, 100, 2000), true, "distinct HID actuation at cap still works");
        Expect(cue.Accept(BrightnessCueSource.Notification, 100, 100, 2040), false, "HID-first WMI duplicate");
        return 0;
    }
}
