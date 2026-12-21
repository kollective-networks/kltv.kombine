#pragma kombine requires 1.6
#pragma kombine module
// The module: a counter of its initializer runs, a list every script adds to, a type and a function
using System.Collections.Generic;

/// <summary>How many times the initializer ran: once per process.</summary>
int Inits = 0;

/// <summary>What the scripts recorded, in order.</summary>
List<string> Seen = new List<string>();

/// <summary>A type of the module: the same type in every script.</summary>
class Widget {
	public string Name;
	public Widget(string name) { Name = name; Seen.Add(name); }
}

/// <summary>A function of the module.</summary>
int Helper(int x) { return x * 2; }

Inits++;
Seen.Add("counter-init");
