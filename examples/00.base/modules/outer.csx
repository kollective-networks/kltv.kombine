#pragma kombine requires 1.6
#pragma kombine module
#load "counter.csx"
// A module loading the module

string OuterName() { return "outer:" + Helper(21); }
Seen.Add("outer-init");
