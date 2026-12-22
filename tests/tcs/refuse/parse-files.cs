//---- a using behind a type
class A { }
using B; //! at the head of the file
//---- a using that gives another name
using Cell = Grid; //! a type has one name
//---- using static
using static Math; //! there is no using static
//---- names that are missing
using ; //! expected the name of a namespace
namespace ; //! expected the name of a namespace
class ; //! expected the name of the type
class A { }
//---- names of two words
using A.B; //! a name of one word
namespace C.D; //! a name of one word
class E { }
//---- a namespace with braces, and a second one
namespace A //! namespace A;
{
    class B { }
}
namespace C; //! one namespace
class D { }
//---- a namespace behind a type
class A { }
namespace B; //! in front of all types
//---- members and statements outside of a type
int count = 0; //! in a file stand types
static void Step() //! in a file stand types
{
    count++;
}
class A { }
count++; //! in a file stand types
//---- a ; behind a type
class A { }; //! no ; behind a type
class B { }
//---- lines with #
#pragma warning disable //! no lines with #
class A
{
    #if DEBUG //! no lines with #
    const int B = 1;
    #endif //! no lines with #
    #region C //! no lines with #
    #endregion //! no lines with #
}
//---- a file that is no program
hello //! in a file stand types
//---- an unknown sign
class A
{
    const int B = 1 ` 2; //! this sign is not in the language
    const int C = 3 § 4; //! letters a to z
}
//---- a comment without an end
class A { }
/* this never ends //! this comment has no end
//---- names with other letters
class Hähne { } //! letters a to z
class A
{
    static int 数 = 1; //! letters a to z
    static int B() => 数; //! letters a to z
}
//---- @ in front of a name
class A
{
    static int B(int @class) => 1; //! @
}
//---- control characters
class A
{
	const int B = 1; // a tab is none
    const int C = 2; //! a control character
    const string D = "a b"; //! C# ends a line at this character
}
//---- a using for all files
global using A; //! write it in every file that needs it
global class B { } //! there is no global
class C { }
