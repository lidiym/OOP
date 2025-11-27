
class Program
{


    public static void Main(string[] args)
        {
            TextWriter save_out = Console.Out;
            TextReader save_in = Console.In;
            var new_out = new StreamWriter(@"output.txt");
            var new_in = new StreamReader(@"input.txt");
            Console.SetOut(new_out);
            Console.SetIn(new_in);


            double t, N;
            double X, Y, p;
            t = Convert.ToInt32(Console.ReadLine());
            N = Convert.ToInt32(Console.ReadLine());
            X = Convert.ToDouble(Console.ReadLine());
            Y = Convert.ToDouble(Console.ReadLine());
            p = 0;

            if (t == 0)
            {
                for (int n = 1; n <= N; n++)
                {


                if (n % 2 == 1)
                {
                p -= Term(n,Y,X);
                }
                else
                {
                p += Term(n, Y, X);
                }
                }
            }
            else if (t == 1)
            {
                int n = 1;
                while (n <= N)
                {
                   

                if (n % 2 == 1)
                {
                    p -= Term(n, Y, X);
                }
                else
                {
                    p += Term(n, Y, X);
                }

                    n++;
                }
            }
            else if (t == 2)
            {
                int n = 1;
                do
                {


                if (n % 2 == 1)
                {
                    p -= Term(n, Y, X);
                }
                else
                {
                    p += Term(n, Y, X);
                }


                    n++;
                } while (n <= N);
            }
            else
            {
                p = 0;
            }

            Console.WriteLine(String.Format("{0:0.0000000}", p));

            Console.SetOut(save_out); new_out.Flush(); new_out.Close();
            Console.SetIn(save_in); new_in.Close();
     }

    static double Term(int n, double Y, double X)
    {
        int power = 2 * n + 1;
        int numerator_Right = 2 * n + 1;
        int numerator_Left = 2*n-1;
        if (n % 2 == 1)
        {
            double term = Math.Pow(Math.Sin(Math.Pow(Y,n)), power) / (numerator_Left * numerator_Right);
            return term;
        }
        else
        {
            double term = Math.Pow(Math.Sin(Math.Pow(X, n)), power) / (numerator_Left * numerator_Right);
            return term;
        }
    }


}


