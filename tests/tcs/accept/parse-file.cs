// A file: names that are used, one namespace, types in any order.
using TinySystem;
using Cave;

namespace Cave;

static class Second
{
    static First Make() => new First { };
}

class First { }
