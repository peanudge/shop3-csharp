(in-package :shop-user)
;;; Theorem-prover connectives no other fixture covers (theorem-prover.lisp): EXISTS (:728), BAGOF next to SETOF
;;; (:765), IMPLY (:628), ENFORCE (:614), :EXTERNAL (:791, no external-access hook, so an ordinary proof), and
;;; FORALL/EXISTS whose bounds are a :FIRST query (find-satisfiers :150). Every method records what its precondition
;;; found in the plan, so :which :all compares both the answer set and its order. The state makes :FIRST matter: the
;;; state yields the block on T1 added last (B) first, and B is red but not clear while A is clear but not red.

(defdomain connectives
    ((:operator (!found ?what ?x) () () ())
     (:operator (!none ?what) () () ())

     ;; EXISTS: blocks ?b that have some clear block on them
     (:method (test-exists)
              ((block ?b) (exists (?x) ((on ?x ?b)) ((clear ?x))))
              ((!found exists ?b)))
     ;; EXISTS with :FIRST bounds: only the first block on ?b is tried
     (:method (test-exists-first)
              ((block ?b) (exists (?x) (:first (on ?x ?b)) ((clear ?x))))
              ((!found exists-first ?b)))
     ;; FORALL: blocks ?b all of whose blocks on top are red
     (:method (test-forall)
              ((block ?b) (on ?y ?b) (forall (?x) ((on ?x ?b)) ((red ?x))))
              ((!found forall ?b)))
     ;; FORALL with :FIRST bounds: only the first block on ?b must be red
     (:method (test-forall-first)
              ((block ?b) (on ?y ?b) (forall (?x) (:first (on ?x ?b)) ((red ?x))))
              ((!found forall-first ?b)))
     ;; :FIRST around a whole EXISTS precondition
     (:method (test-first-exists)
              (:first (block ?b) (exists (?x) ((on ?x ?b)) ((red ?x))))
              ((!found first-exists ?b)))
     ;; BAGOF keeps duplicates and answer order; SETOF drops EQUAL duplicates
     (:method (test-bagof)
              ((bagof ?c (colour ?x ?c) ?cs))
              ((!found bagof ?cs)))
     (:method (test-setof)
              ((setof ?c (colour ?x ?c) ?cs))
              ((!found setof ?cs)))
     (:method (test-bagof-none)
              branch-bag ((bagof ?c (and (colour ?x ?c) (missing ?x)) ?cs))
              ((!found bagof-none ?cs))
              branch-none ()
              ((!none bagof)))
     ;; IMPLY (ground antecedent): holds when the antecedent fails or the consequent holds
     (:method (test-imply ?b)
              branch-yes ((imply (red ?b) (clear ?b)))
              ((!found imply ?b))
              branch-no ()
              ((!none imply)))
     ;; ENFORCE: a clause that holds binds like an ordinary conjunct
     (:method (test-enforce)
              ((enforce (clear ?x) "no clear block"))
              ((!found enforce ?x)))
     ;; :EXTERNAL without an external-access hook is an ordinary proof
     (:method (test-external)
              ((:external (on ?x ?y) (red ?x)))
              ((!found external ?x)))))

(defproblem p-connectives connectives
  ((block a) (block b) (block c) (block d) (block e) (block t1)
   (on a t1) (on b t1) (on c d) (on e d)
   (clear a) (clear c) (clear e)
   (red b) (red c) (red e)
   (colour a red) (colour b blue) (colour c red) (colour d green) (colour e blue))
  ((test-exists) (test-exists-first) (test-forall) (test-forall-first) (test-first-exists)
   (test-bagof) (test-setof) (test-bagof-none)
   (test-imply a) (test-imply b) (test-imply c)
   (test-enforce) (test-external)))
