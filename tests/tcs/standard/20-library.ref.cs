//---- 20.4: a name behind the highest number
namespace Sound;

enum Channel { Left = 2147483647, Right } //! highest number
//---- 20.4: numbers of an enum
namespace Sound;

enum Channel { Left = 1, Right, Both = 0x10, None = -1 }
//---- 20.4: two names for one number
namespace Sound;

enum Channel { Left = 1, Right = 1, Both } //! Left has the number 1 already
//---- 20.4: a number that is worked out
namespace Sound;

enum Channel
{
    Left = 1,
    Right = 2,
    Both = Left | Right, //! a whole number of the kind int
}
//---- 20.4: numbers in other ways to write them
namespace Sound;

enum Way { Left = 0xFF, Right = -1 }
//---- 20.4: numbers in ( ) and with another kind
namespace Sound;

enum Way
{
    Left = (1), //! a whole number of the kind int
    Right = -(2), //! a whole number of the kind int
    Up = 'a', //! a whole number of the kind int
    Down = 2.0, //! a whole number of the kind int
}
