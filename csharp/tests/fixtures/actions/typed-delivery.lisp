;;; Typed PDDL :action domain for the oracle fixtures (ADR-023). Upstream needs :type pddl-domain for :action and
;;; :types; it checks each typed parameter with ENFORCE, which the port replaces by a plain type atom. Every call
;;; here is well-typed, so both read the same: on an ill-typed call upstream signals an error and the port fails.
;;; Type facts are ordinary atoms of the initial state; the :types axioms derive the supertypes.
;;; The loading action is LOAD-PARCEL, not LOAD: upstream interns !LOAD in LOAD's package, COMMON-LISP, which is
;;; locked in SBCL. Upstream also rejects a supertype that is not itself declared (VEHICLE, PLACE), so they are
;;; declared under OBJECT; upstream makes OBJECT axioms of them, the port none (nothing here asks for OBJECT).
(in-package :shop-user)

(defdomain (typed-delivery :type pddl-domain)
  ((:types truck - vehicle
           room hallway - place
           vehicle place parcel - object)
   (:predicates (at ?x ?l) (connected ?a ?b) (in ?p ?v))

   (:action drive
    :parameters (?v - vehicle ?from ?to - place)
    :precondition (and (at ?v ?from) (connected ?from ?to))
    :effect (and (not (at ?v ?from)) (at ?v ?to)))

   (:action load-parcel
    :parameters (?p - parcel ?v - truck ?l - place)
    :precondition (and (at ?p ?l) (at ?v ?l))
    :effect (and (not (at ?p ?l)) (in ?p ?v)))

   ;; Pick a truck next to the parcel's place, drive there, load.
   (:method (deliver ?p)
     ((at ?p ?l) (truck ?t) (at ?t ?from) (connected ?from ?l))
     (:ordered (!drive ?t ?from ?l) (!load-parcel ?p ?t ?l)))))

;;; Two trucks, both next to the parcel's room: two plans.
(defproblem one-parcel typed-delivery
  ((truck t1) (truck t2) (room r1) (room r2) (hallway h1) (parcel p1)
   (at t1 h1) (at t2 r2) (at p1 r1)
   (connected h1 r1) (connected r2 r1) (connected r1 h1))
  ((deliver p1)))

;;; Two parcels in turn; the second delivery depends on where the first truck went.
(defproblem two-parcels typed-delivery
  ((truck t1) (truck t2) (room r1) (room r2) (hallway h1) (parcel p1) (parcel p2)
   (at t1 h1) (at t2 r2) (at p1 r1) (at p2 h1)
   (connected h1 r1) (connected r2 r1) (connected r1 h1) (connected r2 h1))
  ((deliver p1) (deliver p2)))
