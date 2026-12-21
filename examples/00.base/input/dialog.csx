// Standard input: asks two questions, echoes each answer, then reads to the end
int dialog(string[] args){
	System.Console.WriteLine("name?");
	string? name = System.Console.ReadLine();
	System.Console.WriteLine("hello [" + name + "]");
	System.Console.WriteLine("again?");
	string? again = System.Console.ReadLine();
	System.Console.WriteLine("bye [" + again + "]");
	System.Console.WriteLine("end " + System.Console.In.ReadToEnd().Length);
	return 0;
}
