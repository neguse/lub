// What becomes of comments (spaces.cs says how to read this).
//---- comments stand where the line behind them stands
class A
{
  // one
    // two
int b = 1; // three
        /// four
    /// five
  int c = 2;
      // six
}
//-- becomes
class A
{
    // one
    // two
    int b = 1; // three
    /// four
    /// five
    int c = 2;
    // six
}
//---- the lines of a comment move together
class A
{
  /* one
       two
     three */
  int b = 1;
}
//-- becomes
class A
{
    /* one
         two
       three */
    int b = 1;
}
//---- the space between a text and the comment behind it stays
class A
{
    int bb = 1;    // one
    int b = 1;     // two
}
//-- becomes
class A
{
    int bb = 1;    // one
    int b = 1;     // two
}
//---- code in comments is left alone
class A
{
    //int b=1;
    int c = 1/* 2 */;
}
//-- becomes
class A
{
    //int b=1;
    int c = 1/* 2 */;
}
//---- a file of comments alone, without a line break at its end
  // one
    /** two
      * three */ //-- becomes
// one
/** two
  * three */ 