
using System.Runtime.CompilerServices;



int a_1 = 10;
int b = 5;
int a = 3;
int x = 9;
int y = 7;

int F = a_1 + b - a * (x + y * 5);


Console.WriteLine("Значение х=" + x + " Значение y=" + y + " значение y*5=" + (y * 5) + " значение х+y=" + (x + y * 5));
Console.WriteLine("значение a_1=" + a_1 + " значение b=" + b + " значение a_1+b=" + (a_1 + b) + " Значение a=" + a + " Значение a * (x + y * 5)=" + a * (x + y * 5));
Console.WriteLine("Значение a_1+b-a* (x + y * 5)=" + (a_1 + b - a * (x + y * 5)));
Console.WriteLine("F=" + F);


