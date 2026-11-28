// Inserted into the player page before its scripts run (tests/lub-test/Tests/Web.cs).
IDBFactory.prototype.open = () => {
  throw new Error("IndexedDB is blocked");
};
