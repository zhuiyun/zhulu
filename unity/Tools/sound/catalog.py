# key:number of alternates. Every stem is lowercase, with a zero-based decimal suffix.
BANK={
 'nature':'plain:4 forest:4 river:4 stream:3 mountain:3 farm:3 town:3 camp:3 bandit:2 ruin:2 dawn:2 night:2',
 'weather':'wind:4 rain:4 storm:3 snow:2 fog:2 thunder:5 roof:2 leafrain:2 puddle:2 drizzle:2',
 'step':'grass:8 dirt:8 stone:8 gravel:8 wood:8 mud:8 leaves:8 ice:8',
 'army':'hoof:8 cart:5 armor:5 march:3 charge:3 flag:3 reins:3 neigh:3 brake:3',
 'build':'foundation:4 hammer:6 saw:4 beam:4 tile:4 built:4 cancelbuild:2 forge:4 mill:3 coin:4 mortar:3 canvas:3 rig:3',
 'labor':'harvest:6 grain:4 haul:4 weed:4 chop:6 fell:3 mine:6 rubble:3 workdone:2',
 'weapon':'blade:8 pike:6 bow:6 arrow:6 parry:6 heal:4 lance:5 draw:5 rush:4',
 'hit':'clothhit:6 metalhit:6 shieldhit:6 woodhit:6 stonehit:6 groundhit:6 waterhit:6',
 'siege':'winch:4 launch:4 rockfly:3 ram:4 crack:4 collapse:4 fire:3 clash:4',
 'train':'queue:3 drill:3 trained:4 deploy:3 rider:3 gear:2 shortage:2',
 'ui':'tap:3 confirm:3 open:2 close:2 tab:2 select:3 group:2 order:3 reject:2 alert:3'
}
LOOPS=set('wind rain storm snow fog roof leafrain puddle drizzle march charge flag cart fire clash drill'.split())
LOOPS.update(x.split(':')[0] for x in BANK['nature'].split())
ITEMS=[(cat,key,int(n)) for cat,line in BANK.items() for item in line.split() for key,n in [item.split(':')]]
if __name__ == '__main__':
 for k in BANK: print(k,sum(n for c,key,n in ITEMS if c==k),BANK[k])
 print(sum(n for c,key,n in ITEMS))
